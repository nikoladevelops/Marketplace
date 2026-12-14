using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Auth;
using Marketplace.Api.Features.Common;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// Round 6 of the bug hunt: moderation evidence, admins protected from each other, suspended accounts,
// text that looks empty, and the reserved user names.
public sealed class ModerationEvidenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // A buyer wrote to the seller about the ad, and the seller answered.
    private async Task<(TestUser Seller, TestUser Buyer, AdDto Ad)> ChatAsync()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        (await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Is it still available?" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await seller.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{buyer.UserName}/messages", new { body = "Send me the deposit first." }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        return (seller, buyer, ad);
    }

    private static Task<HttpResponseMessage> ReportAsync(TestUser reporter, int adId, string partner) =>
        reporter.Client.PostAsJsonAsync($"/api/chat/threads/{adId}/{partner}/report",
            new { reason = "Scam", description = "Asked me to pay a deposit before seeing the item." });

    // ---------------------------------------------------------------- evidence

    [Fact]
    public async Task A_reported_seller_cannot_delete_the_ad_and_its_chat_before_a_moderator_saw_it()
    {
        var (seller, buyer, ad) = await ChatAsync();
        (await ReportAsync(buyer, ad.Id, seller.UserName)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var refused = await seller.Client.DeleteAsync($"/api/ads/{ad.Id}");

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await refused.ProblemCodeAsync()).ShouldBe("under_review");

        // Once the report is dismissed, the ad can go.
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        var reports = await admin.Client.GetFromJsonAsync<PagedDto<ReportDto>>($"/api/admin/reports?reportedUserId={seller.Id}", TestData.Json);
        (await admin.Client.PostAsJsonAsync($"/api/admin/reports/{reports!.Items[0].Id}/resolve", new { action = "Dismissed" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await seller.Client.DeleteAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_seller_who_reported_a_buyer_can_still_delete_the_ad()
    {
        var (seller, buyer, ad) = await ChatAsync();
        (await ReportAsync(seller, ad.Id, buyer.UserName)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await seller.Client.DeleteAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task An_admin_can_delete_an_ad_that_is_under_review()
    {
        var (seller, buyer, ad) = await ChatAsync();
        (await ReportAsync(buyer, ad.Id, seller.UserName)).StatusCode.ShouldBe(HttpStatusCode.Created);
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);

        (await admin.Client.DeleteAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_reported_user_cannot_delete_their_account_before_a_moderator_saw_the_report()
    {
        var (seller, buyer, ad) = await ChatAsync();
        (await ReportAsync(seller, ad.Id, buyer.UserName)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var refused = await buyer.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me")
        {
            Content = JsonContent.Create(new { password = ApiFactory.Password }),
        });

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await refused.ProblemCodeAsync()).ShouldBe("under_review");
        (await buyer.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---------------------------------------------------------------- admins and other admins' ads

    [Fact]
    public async Task An_admin_cannot_edit_or_delete_another_admins_ad()
    {
        TestUser owner = await factory.CreateUserAsync(Roles.Admin);
        TestUser other = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await owner.Client.CreateAdAsync();

        AdDto seen = await (await other.Client.GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();
        var edit = await other.Client.PutAsJsonAsync($"/api/ads/{ad.Id}", TestData.NewAd(ad.Images[0].Id, title: "Changed by someone else"));
        var delete = await other.Client.DeleteAsync($"/api/ads/{ad.Id}");

        seen.CanEdit.ShouldBeFalse();
        edit.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await owner.Client.GetFromJsonAsync<AdDto>($"/api/ads/{ad.Id}", TestData.Json))!.Title.ShouldBe(ad.Title);
    }

    [Fact]
    public async Task An_admin_can_still_moderate_a_sellers_ad()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await seller.Client.CreateAdAsync();

        (await (await admin.Client.GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>()).CanEdit.ShouldBeTrue();
        (await admin.Client.PutAsJsonAsync($"/api/ads/{ad.Id}", TestData.NewAd(ad.Images[0].Id, title: "Edited by a moderator")))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.Client.DeleteAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---------------------------------------------------------------- suspended sellers

    [Fact]
    public async Task Nobody_can_open_a_new_chat_about_a_suspended_sellers_hidden_ad()
    {
        var (seller, buyer, ad) = await ChatAsync();
        TestUser stranger = await factory.CreateUserAsync();
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{seller.Id}/ban", new { reason = "Scam" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var leaked = await stranger.Client.GetAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}");
        var existing = await buyer.Client.GetAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}");

        leaked.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await leaked.Content.ReadAsStringAsync()).ShouldNotContain(ad.Title);
        existing.StatusCode.ShouldBe(HttpStatusCode.OK); // the buyer's own chat stays readable
        (await admin.Client.GetAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_suspended_accounts_picture_is_hidden_like_the_rest_of_its_profile()
    {
        var (seller, buyer, ad) = await ChatAsync();
        (await seller.Client.PutAsync("/api/me/avatar", TestData.ImageForm(TestData.Png))).StatusCode.ShouldBe(HttpStatusCode.OK);
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{seller.Id}/ban", new { reason = "Offensive picture" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        string profile = await factory.CreateClient().GetStringAsync($"/api/users/{seller.UserName}");
        string thread = await buyer.Client.GetStringAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}");
        string inbox = await buyer.Client.GetStringAsync("/api/chat/conversations");
        string forAdmin = await admin.Client.GetStringAsync($"/api/users/{seller.UserName}");

        profile.ShouldContain("\"avatarUrl\":null");
        thread.ShouldNotContain("/files/avatars/");
        inbox.ShouldNotContain("/files/avatars/");
        forAdmin.ShouldContain("/files/avatars/");
    }

    [Fact]
    public async Task Blocking_someone_clears_the_unread_badge_their_old_messages_left()
    {
        var (seller, buyer, _) = await ChatAsync();
        (await seller.Client.GetFromJsonAsync<UnreadDto>("/api/chat/unread-count", TestData.Json))!.Count.ShouldBe(1);

        (await seller.Client.PutAsync($"/api/users/{buyer.UserName}/block", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await seller.Client.GetFromJsonAsync<UnreadDto>("/api/chat/unread-count", TestData.Json))!.Count.ShouldBe(0);
        (await buyer.Client.GetFromJsonAsync<UnreadDto>("/api/chat/unread-count", TestData.Json))!.Count.ShouldBe(1); // only mine
    }

    // ---------------------------------------------------------------- text that looks empty

    private static string Repeat(int codePoint, int count) => new((char)codePoint, count);

    [Theory]
    [InlineData(0x3164)] // Hangul filler
    [InlineData(0x2800)] // blank Braille pattern
    [InlineData(0xFFA0)] // half-width Hangul filler
    public async Task A_title_of_blank_letters_is_refused(int blank)
    {
        TestUser seller = await factory.CreateUserAsync();
        AdRequest ad = TestData.NewAd(await seller.Client.UploadImageAsync()) with { Title = Repeat(blank, 10) };

        var response = await seller.Client.PostAsJsonAsync("/api/ads", ad);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("title");
    }

    [Theory]
    [InlineData(0x00A0)] // no-break space
    [InlineData(0x3000)] // ideographic space
    [InlineData(0x2003)] // em space
    public async Task Other_kinds_of_space_cannot_pad_a_description_to_its_minimum(int space)
    {
        TestUser seller = await factory.CreateUserAsync();
        AdRequest ad = TestData.NewAd(await seller.Client.UploadImageAsync()) with { Description = "Good" + Repeat(space, 40) + "phone" };

        var response = await seller.Client.PostAsJsonAsync("/api/ads", ad);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("description");
    }

    [Fact]
    public async Task A_unicode_line_separator_cannot_break_a_one_line_title()
    {
        TestUser seller = await factory.CreateUserAsync();
        AdRequest ad = TestData.NewAd(await seller.Client.UploadImageAsync()) with { Title = "Red" + (char)0x2028 + "chair" + (char)0x2029 + "set" };

        var response = await seller.Client.PostAsJsonAsync("/api/ads", ad);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.ReadAsync<AdDto>()).Title.ShouldBe("Red chair set");
    }

    [Fact]
    public void Cleaning_turns_unicode_separators_into_line_breaks_and_spaces()
    {
        string text = "Line one" + (char)0x2028 + "line" + (char)0x00A0 + (char)0x00A0 + "two" + (char)0x3164;

        TextRules.Clean(text).ShouldBe("Line one\nline two");
        TextRules.CleanLine(text).ShouldBe("Line one line two");
    }

    // ---------------------------------------------------------------- reserved names

    [Theory]
    [InlineData("badminton", false)]
    [InlineData("transporter", false)]
    [InlineData("sysadmin", true)]
    [InlineData("admin_7", true)]
    [InlineData("Support24", true)]
    [InlineData("the.moderator", true)]
    public void Only_names_that_start_or_end_like_staff_are_reserved(string userName, bool reserved) =>
        AuthEndpoints.IsReservedUserName(userName).ShouldBe(reserved);

    [Fact]
    public async Task Someone_can_register_as_badminton()
    {
        var response = await factory.CreateClient().RegisterAsync("badminton", "badminton@example.com", ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private sealed record ReportDto(int Id);

    private sealed record UnreadDto(int Count);
}
