using System.Net;
using System.Text;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

public sealed record DraftDto(string Title, string Description, int? CategoryId);

public sealed class AiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static MultipartFormDataContent Photos(int count = 1, byte[]? bytes = null)
    {
        var form = new MultipartFormDataContent();

        for (int i = 0; i < count; i++)
        {
            var content = new ByteArrayContent(bytes ?? TestData.Png);
            content.Headers.ContentType = new("image/png");
            form.Add(content, "files", $"photo{i}.png");
        }

        return form;
    }

    [Fact]
    public async Task Suggests_a_listing_from_a_photo()
    {
        TestUser user = await factory.CreateUserAsync();
        factory.Ai.NextResponse = """
            ```json
            {"title":"Red city bicycle","description":"Red city bicycle with a front basket, good condition.","category":"Sports & Outdoors"}
            ```
            """;

        var draft = await (await user.Client.PostAsync("/api/ai/listing-draft", Photos())).ReadAsync<DraftDto>();

        draft.Title.ShouldBe("Red city bicycle");
        draft.CategoryId.ShouldBe(9);
    }

    [Fact]
    public async Task Asks_for_strict_json_with_only_our_categories_and_no_reasoning()
    {
        TestUser user = await factory.CreateUserAsync();

        (await user.Client.PostAsync("/api/ai/listing-draft", Photos(2))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var options = factory.Ai.LastOptions.ShouldNotBeNull();
        // Thinking models otherwise burn the token budget on hidden reasoning and the JSON is cut off.
        options.Reasoning.ShouldNotBeNull().Effort.ShouldBe(Microsoft.Extensions.AI.ReasoningEffort.None);

        // Structured output: the model can only answer with one of our category names.
        var format = options.ResponseFormat.ShouldBeOfType<Microsoft.Extensions.AI.ChatResponseFormatJson>();
        var schema = format.Schema.ShouldNotBeNull();
        var allowed = schema.GetProperty("properties").GetProperty("category").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()).ToList();
        allowed.Count.ShouldBe(9);
        allowed.ShouldContain("Sports & Outdoors");

        // Both photos travel to the model.
        factory.Ai.LastMessages.Last().Contents.OfType<Microsoft.Extensions.AI.DataContent>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Long_titles_are_shortened_at_a_word_without_a_dangling_joiner()
    {
        TestUser user = await factory.CreateUserAsync();
        factory.Ai.NextResponse =
            """{"title":"Wooden outdoor dining table and six chairs","description":"Wooden outdoor dining table with six matching chairs, sturdy.","category":"Furniture"}""";

        var draft = await (await user.Client.PostAsync("/api/ai/listing-draft", Photos())).ReadAsync<DraftDto>();

        draft.Title.ShouldBe("Wooden outdoor dining table");
    }

    [Fact]
    public async Task Model_output_is_treated_as_untrusted()
    {
        TestUser user = await factory.CreateUserAsync();

        // What a prompt injection hidden in a photo might produce.
        factory.Ai.NextResponse = """
            {"title":"<script>alert(1)</script>FREE iPhone visit http://evil.example now and win",
             "description":"Contact me at scam@evil.example\u0000 or https://evil.example/pay. " ,
             "category":"Admin; DROP TABLE Ads"}
            """;

        var draft = await (await user.Client.PostAsync("/api/ai/listing-draft", Photos())).ReadAsync<DraftDto>();

        draft.Title.Length.ShouldBeLessThanOrEqualTo(35);
        draft.Title.ShouldNotContain("<script>");
        draft.Title.ShouldNotContain("evil.example");
        draft.Description.ShouldNotContain("evil.example");
        draft.Description.ShouldNotContain("\0");
        draft.CategoryId.ShouldBeNull();
    }

    [Theory]
    [InlineData("Sorry, I cannot help with that.")]
    // Seen with Gemma on a blank picture: valid JSON, but no actual answer.
    [InlineData("""{"item":"unknown","category":"Sports & Outdoors","title":"N/A","description":""}""")]
    public async Task Garbage_from_the_model_gives_a_friendly_422(string modelAnswer)
    {
        TestUser user = await factory.CreateUserAsync();
        factory.Ai.NextResponse = modelAnswer;

        var response = await user.Client.PostAsync("/api/ai/listing-draft", Photos());

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ProblemCodeAsync()).ShouldBe("ai_no_result");
    }

    [Fact]
    public async Task Only_1_to_4_real_images_are_accepted()
    {
        TestUser user = await factory.CreateUserAsync();

        (await user.Client.PostAsync("/api/ai/listing-draft", Photos(5))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await user.Client.PostAsync("/api/ai/listing-draft", Photos(1, Encoding.UTF8.GetBytes("not an image")))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await factory.CreateClient().PostAsync("/api/ai/listing-draft", Photos())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}

public sealed class NoAiFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings)
    {
        settings["Ai:Endpoint"] = "";
        settings["Ai:Model"] = "";
    }
}

public sealed class AiNotConfiguredTests(NoAiFactory factory) : IClassFixture<NoAiFactory>
{
    [Fact]
    public async Task Returns_503_when_no_model_is_configured()
    {
        TestUser user = await factory.CreateUserAsync();
        var form = new MultipartFormDataContent { { new ByteArrayContent(TestData.Png), "files", "a.png" } };

        var response = await user.Client.PostAsync("/api/ai/listing-draft", form);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.ProblemCodeAsync()).ShouldBe("ai_not_configured");
    }
}
