using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// Invisible characters (zero-width spaces, right-to-left overrides) can make text look different from
// what it is, or make "empty" text pass a length check. Every text users write is cleaned the same way.
public sealed class TextCleaningTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Invisible = "​‌‍⁠‮​‌‍⁠‮​‌";

    [Fact]
    public async Task A_chat_message_made_of_invisible_characters_is_refused()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        string thread = $"/api/chat/threads/{ad.Id}/{seller.UserName}/messages";

        var empty = await buyer.Client.PostAsJsonAsync(thread, new { body = Invisible });
        var sent = await buyer.Client.PostAsJsonAsync(thread, new { body = "Is it‮ still available?" });

        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        sent.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await sent.Content.ReadAsStringAsync()).ShouldContain("Is it still available?");
    }

    [Fact]
    public async Task A_report_made_of_invisible_characters_is_refused()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Hi" });

        var report = await seller.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{buyer.UserName}/report",
            new { reason = "Spam", description = Invisible + Invisible }); // 24 characters: long enough for the length check

        report.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Profile_descriptions_are_cleaned_and_may_not_contain_links()
    {
        TestUser user = await factory.CreateUserAsync();

        var withLink = await user.Client.PutAsJsonAsync("/api/me/profile",
            new { description = "Cheaper on my-shop.com", phoneNumber = (string?)null, showPhone = false, showEmail = false });
        var hidden = await user.Client.PutAsJsonAsync("/api/me/profile",
            new { description = "Hi​ there", phoneNumber = (string?)null, showPhone = false, showEmail = false });

        withLink.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        hidden.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await hidden.Content.ReadAsStringAsync()).ShouldContain("\"Hi there\"");
    }
}
