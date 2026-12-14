using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Marketplace.Api.Infrastructure.Localization;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// The web app sends Accept-Language: bg when the user picks Bulgarian. Every message the API shows
// to people must then be in Bulgarian, including the built-in validation and account messages.
public sealed class LocalizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private HttpClient Bulgarian(HttpClient? client = null)
    {
        client ??= factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("bg");
        return client;
    }

    [Fact]
    public async Task Error_messages_are_english_by_default_and_bulgarian_on_request()
    {
        var english = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = $"nobody{Guid.NewGuid():N}", password = "Wrong-Passw0rd!" });
        var bulgarian = await Bulgarian().PostAsJsonAsync("/api/auth/login", new { login = $"nobody{Guid.NewGuid():N}", password = "Wrong-Passw0rd!" });

        (await DetailAsync(english)).ShouldBe("Wrong user name or password.");
        (await DetailAsync(bulgarian)).ShouldBe("Грешно потребителско име или парола.");
    }

    [Fact]
    public async Task Built_in_validation_messages_are_translated_with_their_field_names()
    {
        TestUser user = await factory.CreateUserAsync();
        Bulgarian(user.Client);

        var response = await user.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(Guid.NewGuid()) with { Title = null! });

        (await FieldErrorsAsync(response)).ShouldContain("Полето „Заглавие“ е задължително.");
    }

    [Fact]
    public async Task Messages_with_numbers_are_translated()
    {
        TestUser user = await factory.CreateUserAsync();
        Bulgarian(user.Client);
        Guid image = await user.Client.UploadImageAsync();

        var response = await user.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Title = "ab​​​" });

        (await FieldErrorsAsync(response)).ShouldContain("Заглавието трябва да има поне 3 видими знака.");
    }

    [Fact]
    public async Task Account_messages_from_registration_are_translated()
    {
        TestUser existing = await factory.CreateUserAsync();
        HttpClient client = Bulgarian();

        var taken = await client.RegisterAsync(existing.UserName, "fresh@example.com", ApiFactory.Password);
        var weak = await client.RegisterAsync("weakling2", "weak2@example.com", "abcdefgh");

        string takenErrors = await FieldErrorsAsync(taken);
        string weakErrors = await FieldErrorsAsync(weak);
        takenErrors.ShouldContain($"Потребителското име „{existing.UserName}“ е заето.");
        weakErrors.ShouldContain("Паролата трябва да съдържа поне една цифра.");
        weakErrors.ShouldNotMatch("[A-Za-z]{6,}"); // no English sentences left
    }

    [Fact]
    public async Task Texts_inside_normal_answers_are_translated_too()
    {
        TestUser seller = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        TestUser buyer = await factory.CreateUserAsync();
        await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Hi" });
        await buyer.Client.PutAsync($"/api/users/{seller.UserName}/block", null);
        Bulgarian(buyer.Client);

        string thread = await buyer.Client.GetStringAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}");

        JsonDocument.Parse(thread).RootElement.GetProperty("cannotSendReason").GetString()
            .ShouldBe("Блокирали сте този потребител. Отблокирайте го, за да му пишете.");
    }

    [Theory]
    [InlineData("bg", "Грешно потребителско име или парола.")]
    [InlineData("bg-BG,bg;q=0.9,en;q=0.8", "Грешно потребителско име или парола.")]
    [InlineData("en;q=0.4, bg;q=0.9", "Грешно потребителско име или парола.")] // the weights decide, not the order
    [InlineData("en-US,en;q=0.9,bg;q=0.8", "Wrong user name or password.")]
    [InlineData("de", "Wrong user name or password.")] // a language we do not have: English
    [InlineData("not a language ;;; q=x", "Wrong user name or password.")] // garbage is ignored, not an error
    public async Task The_browsers_preferred_language_wins(string acceptLanguage, string expected)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", acceptLanguage);

        var response = await client.PostAsJsonAsync("/api/auth/login", new { login = $"nobody{Guid.NewGuid():N}", password = "Wrong-Passw0rd!" });

        (await DetailAsync(response)).ShouldBe(expected);
    }

    // A translation that loses or invents a {0} would show the wrong number or throw a FormatException.
    [Fact]
    public void Every_translation_keeps_the_placeholders_of_its_english_text()
    {
        foreach (var (english, bulgarian) in Translations.Bulgarian)
        {
            Placeholders(bulgarian).ShouldBe(Placeholders(english), english);
        }

        static string[] Placeholders(string text) =>
            Regex.Matches(text, @"\{(field|\d)\}").Select(m => m.Value).Order().ToArray();
    }

    [Fact]
    public void Values_inside_a_message_are_kept_and_unknown_messages_stay_english()
    {
        Translations.Translate("You can have at most 40 ads. Delete one or upgrade to Premium.", "bg")
            .ShouldBe("Можете да имате най-много 40 обяви. Изтрийте някоя или преминете към Премиум.");
        // A user name that happens to be a field name is a value, not a field: it stays as typed.
        Translations.Translate("Username 'Title' is already taken.", "bg").ShouldBe("Потребителското име „Title“ е заето.");
        Translations.Translate("The Title field is required.", "bg").ShouldBe("Полето „Заглавие“ е задължително.");
        Translations.Translate("A message nobody translated.", "bg").ShouldBe("A message nobody translated.");
        Translations.Translate("Wrong user name or password.", "en").ShouldBe("Wrong user name or password.");
    }

    private static async Task<string?> DetailAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString();

    private static async Task<string> FieldErrorsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
        return string.Join(" | ", errors.EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(m => m.GetString())));
    }
}
