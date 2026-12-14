using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Uploads;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.IntegrationTests;

// Ways to probe, trick or wedge the API that the feature tests do not cover.
public sealed class AbuseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string login, string password = "Wrong-Passw0rd!") =>
        client.PostAsJsonAsync("/api/auth/login", new { login, password });

    // If only real accounts asked for the security check after a few wrong passwords, a 428
    // would tell anyone that an email address is registered.
    [Fact]
    public async Task Unknown_and_real_accounts_answer_wrong_passwords_the_same_way()
    {
        TestUser real = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();
        string unknown = $"nobody{Guid.NewGuid():N}@example.com";

        var realAnswers = new List<HttpStatusCode>();
        var unknownAnswers = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            realAnswers.Add((await LoginAsync(client, real.Email)).StatusCode);
            unknownAnswers.Add((await LoginAsync(client, unknown)).StatusCode);
        }

        unknownAnswers.ShouldBe(realAnswers);
    }

    // Failures on a user name must not make the account's email ask for the check too: that would
    // tell anyone which email belongs to a (public) user name.
    [Fact]
    public async Task Wrong_passwords_on_a_user_name_do_not_reveal_its_email()
    {
        TestUser real = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        for (int i = 0; i < 4; i++)
        {
            (await LoginAsync(client, real.UserName)).StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.PreconditionRequired);
        }

        (await LoginAsync(client, real.UserName)).StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        (await LoginAsync(client, real.Email)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_suspended_user_can_still_sign_out()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser user = await factory.CreateUserAsync();
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{user.Id}/ban", new { reason = "Spam" })).EnsureSuccessStatusCode();

        var logout = await user.Client.PostAsync("/api/auth/logout", null);

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        logout.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("marketplace_session=;"));
    }

    [Fact]
    public async Task A_deleted_user_can_still_sign_out()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser user = await factory.CreateUserAsync();
        (await admin.Client.DeleteAsync($"/api/admin/users/{user.Id}")).EnsureSuccessStatusCode();

        (await user.Client.PostAsync("/api/auth/logout", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // Enums travel as names. A number like 99 is no valid value and must not reach the database.
    [Theory]
    [InlineData("""{"action": 99}""")]
    [InlineData("""{"action": 1}""")]
    public async Task Enum_values_must_be_sent_by_name(string json)
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);

        var response = await admin.Client.PostAsync("/api/admin/reports/1/resolve",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("a\0b")]
    [InlineData("%")]
    [InlineData("\uD800")]
    public async Task The_admin_user_search_accepts_any_text(string search)
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);

        var response = await admin.Client.GetAsync("/api/admin/users?search=" + Uri.EscapeDataString(search.Replace("\uD800", "x")) + (search == "\uD800" ? "%ED%A0%80" : ""));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_unused_upload_limit_holds_for_parallel_uploads()
    {
        TestUser user = await factory.CreateUserAsync();

        await Task.WhenAll(Enumerable.Range(0, UploadEndpoints.MaxPendingUploadsPerUser + 10)
            .Select(_ => user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(TestData.Png))));

        int pending = 0;
        await factory.UseDbAsync(async db => pending = await db.AdImages.CountAsync(i => i.OwnerId == user.Id && i.AdId == null));
        pending.ShouldBeLessThanOrEqualTo(UploadEndpoints.MaxPendingUploadsPerUser);
    }

    [Fact]
    public async Task Ai_titles_are_one_line()
    {
        TestUser user = await factory.CreateUserAsync();
        factory.Ai.NextResponse = System.Text.Json.JsonSerializer.Serialize(new
        {
            shows_item_for_sale = true, item = "bike", category = "Sports & Outdoors",
            title = "Red\n\nbicycle", description = "A red city bicycle in good condition with a basket.",
        });

        try
        {
            var draft = await (await user.Client.PostAsync("/api/ai/listing-draft", AiTests.Photos())).ReadAsync<DraftDto>();
            draft.Title.ShouldBe("Red bicycle");
        }
        finally
        {
            factory.Ai.NextResponse = """{"title":"Red bicycle","description":"A red city bicycle in good condition with a basket.","category":"Sports & Outdoors"}""";
        }
    }

    // Parallel avatar uploads: only one can win, and the pictures of the others must not stay on disk.
    [Fact]
    public async Task Parallel_avatar_uploads_leave_exactly_one_file()
    {
        TestUser user = await factory.CreateUserAsync();

        await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => user.Client.PutAsync("/api/me/avatar", TestData.ImageForm(TestData.Png))));

        string? key = null;
        await factory.UseDbAsync(async db => key = await db.Users.Where(u => u.Id == user.Id).Select(u => u.AvatarKey).FirstAsync());
        string[] files = Directory.GetFiles(Path.Combine(factory.StoragePath, "avatars"));

        files.Select(f => "avatars/" + Path.GetFileName(f)).ShouldBe([key!]);
    }

    [Fact]
    public async Task A_suspended_users_profile_no_longer_shows_their_text_or_contact_details()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser scammer = await factory.CreateUserAsync(phone: "0888123456", showPhone: true);
        (await scammer.Client.PutAsJsonAsync("/api/me/profile",
            new { description = "Pay by bank transfer only, I ship the same day", phoneNumber = "0888123456", showPhone = true, showEmail = true })).EnsureSuccessStatusCode();
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{scammer.Id}/ban", new { reason = "Scam" })).EnsureSuccessStatusCode();

        string publicView = await factory.CreateClient().GetStringAsync($"/api/users/{scammer.UserName}");
        string adminView = await admin.Client.GetStringAsync($"/api/users/{scammer.UserName}");

        publicView.ShouldContain("\"isBanned\":true");
        publicView.ShouldNotContain("bank transfer");
        publicView.ShouldContain("\"phone\":null");
        publicView.ShouldContain("\"email\":null");
        adminView.ShouldContain("bank transfer", customMessage: "admins still see everything to review the account");
    }

    // Broken JSON or a word where a number belongs is the client's mistake: a 400 that says so, with a
    // code the app can use. (Logging each one as a server error would let anyone flood the logs.)
    [Theory]
    [InlineData("POST", "/api/auth/login", "{bad")]
    [InlineData("POST", "/api/auth/login", "{\"login\": 5}")]
    [InlineData("GET", "/api/ads/by-ids?ids=abc", null)]
    [InlineData("POST", "/api/recommendations", null)]
    public async Task Unreadable_requests_get_a_clear_400(string method, string url, string? body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);

        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        var response = await factory.CreateClient().SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ProblemCodeAsync()).ShouldBe("bad_request");
        (await response.Content.ReadAsStringAsync()).ShouldContain("could not be read");
    }
}
