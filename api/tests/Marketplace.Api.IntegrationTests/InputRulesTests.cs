using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// The rules for what people may type when they register, publish an ad, chat or report,
// including the tricks that pass a naive check (padding with line breaks, lookalike names, ...).
public sealed class InputRulesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<AdDto> CreatedAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<AdDto>();
    }

    private static string Unique(string prefix) => prefix + Guid.NewGuid().ToString("N")[..6];

    // ---------------------------------------------------------------- registration

    [Theory]
    [InlineData("...")] // only separators: looks empty, and "/users/..." is a confusing link
    [InlineData("-ab")]
    [InlineData("ab_")]
    [InlineData("a..b")]
    [InlineData("a_-b")]
    public async Task User_names_start_and_end_with_a_letter_or_digit_and_have_no_double_separators(string userName)
    {
        var response = await factory.CreateClient().RegisterAsync(userName, $"{Unique("m")}@example.com", ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("userName", Case.Insensitive);
    }

    [Theory]
    [InlineData("admin_7")]
    [InlineData("Support")]
    [InlineData("the.moderator")]
    [InlineData("Marketplace_bg")]
    [InlineData("ad-min")]
    public async Task Names_that_pass_for_staff_are_reserved(string userName)
    {
        var response = await factory.CreateClient().RegisterAsync(userName, $"{Unique("m")}@example.com", ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("reserved");
    }

    [Theory]
    [InlineData("ivan.petrov")]
    [InlineData("maria_88")]
    [InlineData("g-k")]
    public async Task Normal_user_names_are_accepted(string userName)
    {
        // A random tail keeps the names unique between test runs, the shape stays the same.
        string name = userName + Guid.NewGuid().ToString("N")[..4];

        var response = await factory.CreateClient().RegisterAsync(name, $"{Unique("m")}@example.com", ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("name@localhost")]
    [InlineData("two words@example.com")]
    [InlineData("<script>@example.com")]
    [InlineData("a@b@example.com")]
    [InlineData("name@example..com")]
    [InlineData("name@.example.com")]
    [InlineData("na\0me@example.com")]
    [InlineData("name@exa​mple.com")]
    public async Task Emails_must_look_like_real_addresses(string email)
    {
        var response = await factory.CreateClient().RegisterAsync(Unique("e"), email, ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("email", Case.Insensitive);
    }

    [Fact]
    public async Task An_email_differing_only_in_case_or_spaces_is_taken()
    {
        string email = $"{Unique("Case")}@Example.com";
        (await factory.CreateClient().RegisterAsync(Unique("c"), email, ApiFactory.Password)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var again = await factory.CreateClient().RegisterAsync(Unique("c"), "  " + email.ToLowerInvariant() + " ", ApiFactory.Password);

        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).ShouldContain("already taken");
    }

    [Fact]
    public async Task A_new_password_must_differ_from_the_current_one()
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await user.Client.PostAsJsonAsync("/api/me/password",
            new { currentPassword = ApiFactory.Password, newPassword = ApiFactory.Password });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("newPassword");
    }

    // ---------------------------------------------------------------- ads

    [Fact]
    public async Task Titles_and_locations_are_one_line()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads",
            TestData.NewAd(image, title: "Oak\n\n\ntable", location: "Sofia\r\nLozenets"));

        AdDto ad = await CreatedAsync(response);
        ad.Title.ShouldBe("Oak table");
        ad.Location.ShouldBe("Sofia Lozenets");
    }

    [Fact]
    public async Task Line_breaks_do_not_count_towards_the_minimum_description_length()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads",
            TestData.NewAd(image) with { Description = "Good" + new string('\n', 30) + "phone" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("description");
    }

    [Fact]
    public async Task Long_runs_of_empty_lines_are_shortened_to_one_empty_line()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads",
            TestData.NewAd(image) with { Description = "Very good phone.   \n\n\n\n\n\n  Charger included, box too." });

        AdDto ad = await CreatedAsync(response);
        ad.Description.ShouldBe("Very good phone.\n\nCharger included, box too.");
    }

    [Fact]
    public async Task Stacked_combining_marks_are_removed()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();
        string zalgo = "Lamp" + new string('̶', 20) + new string('҉', 10);

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image, title: zalgo));

        AdDto ad = await CreatedAsync(response);
        ad.Title.Length.ShouldBeLessThanOrEqualTo("Lamp".Length + 2);
    }

    [Fact]
    public async Task Accents_written_as_combining_marks_are_kept()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        // "и" + combining grave accent: how "ѝ" is often typed in Bulgarian.
        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image, title: "Сто́л ѝ шкаф"));

        AdDto ad = await CreatedAsync(response);
        ad.Title.ShouldBe("Сто́л ѝ шкаф".Normalize());
    }

    [Theory]
    [InlineData(0.99)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1_000_000.01)]
    public async Task Prices_outside_1_to_1_000_000_are_rejected(decimal price)
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Price = price });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("price", Case.Insensitive);
    }

    // Strings, because attributes cannot hold exact decimals (1.005 would arrive as 1.00499...).
    [Theory]
    [InlineData("1.005", "1.01")] // halves round up, like on a price tag
    [InlineData("19.994", "19.99")]
    [InlineData("999999.999", "1000000")]
    public async Task Prices_are_rounded_to_cents(string sentText, string storedText)
    {
        decimal sent = decimal.Parse(sentText, System.Globalization.CultureInfo.InvariantCulture);
        decimal stored = decimal.Parse(storedText, System.Globalization.CultureInfo.InvariantCulture);
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Price = sent });

        (await CreatedAsync(response)).Price.ShouldBe(stored);
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    [InlineData(-90.5, 10)]
    public async Task Coordinates_must_be_on_earth(double latitude, double longitude)
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads",
            TestData.NewAd(image) with { Latitude = latitude, Longitude = longitude });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Five_images_are_rejected()
    {
        TestUser seller = await factory.CreateUserAsync();
        var images = new List<Guid>();

        for (int i = 0; i < 5; i++)
        {
            images.Add(await seller.Client.UploadImageAsync());
        }

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(images[0]) with { ImageIds = [.. images] });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_very_long_search_is_cut_instead_of_making_the_database_work_hard()
    {
        var response = await factory.CreateClient().GetAsync("/api/ads?q=" + new string('a', 20_000));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---------------------------------------------------------------- chat and reports

    [Fact]
    public async Task Line_breaks_do_not_count_towards_the_minimum_report_length()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        (await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Hi" })).EnsureSuccessStatusCode();
        (await seller.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{buyer.UserName}/messages", new { body = "Hello" })).EnsureSuccessStatusCode();

        var response = await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/report",
            new { reason = "Spam", description = "bad" + new string('\n', 25) + "man" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Chat_messages_keep_at_most_one_empty_line_in_a_row()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        var response = await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages",
            new { body = "Hi!" + new string('\n', 200) + "Is it available?" });

        string body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("body").GetString()!;
        body.ShouldBe("Hi!\n\nIs it available?");
    }
}
