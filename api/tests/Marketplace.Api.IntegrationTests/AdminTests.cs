using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.IntegrationTests;

public sealed record AdminUserDto(string Id, string UserName, List<string> Roles, string Status, int AdCount, int ReportCount);

public sealed record ReportDto(int Id, string ReporterUserName, string ReportedUserName, string Status, string? ActionTaken);

public sealed record ReportChatDto(ReportDto Report, List<MessageDto> Messages);

public sealed class AdminTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Admin_endpoints_need_the_admin_role()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser premium = await factory.CreateUserAsync(Roles.Premium);

        (await factory.CreateClient().GetAsync("/api/admin/users")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await seller.Client.GetAsync("/api/admin/users")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await premium.Client.PostAsJsonAsync($"/api/admin/users/{seller.Id}/ban", new { reason = "x" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_bans_a_user_and_the_ban_is_logged_and_reversible()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser target = await factory.CreateUserAsync();

        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{target.Id}/ban", new { reason = "Spam" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await target.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await admin.Client.PostAsync($"/api/admin/users/{target.Id}/unban", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        string history = await admin.Client.GetStringAsync($"/api/admin/users/{target.Id}/ban-history");
        history.ShouldContain("\"Ban\"");
        history.ShouldContain("\"Unban\"");

        // The old session was ended by the ban; signing in again works after the unban.
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = target.UserName, password = ApiFactory.Password });
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_suspended_users_ads_and_chats_disappear_until_the_suspension_is_lifted()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        string title = "Hidden " + Guid.NewGuid().ToString("N")[..10];
        AdDto ad = await seller.Client.CreateAdAsync(title);
        string messages = $"/api/chat/threads/{ad.Id}/{seller.UserName}/messages";
        (await buyer.Client.PostAsJsonAsync(messages, new { body = "Is it still available?" })).EnsureSuccessStatusCode();

        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{seller.Id}/ban", new { reason = "Scam" })).EnsureSuccessStatusCode();

        (await SearchAsync(buyer.Client, title)).ShouldBeEmpty();
        (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.Client.GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.Client.GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK, "admins still see it to review it");
        (await buyer.Client.PostAsJsonAsync(messages, new { body = "Hello?" })).IsSuccessStatusCode.ShouldBeFalse();

        (await admin.Client.PostAsync($"/api/admin/users/{seller.Id}/unban", null)).EnsureSuccessStatusCode();

        (await SearchAsync(buyer.Client, title)).Select(a => a.Id).ShouldBe([ad.Id]);
        (await buyer.Client.PostAsJsonAsync(messages, new { body = "Hello again" })).EnsureSuccessStatusCode();
    }

    private static async Task<List<AdSummaryDto>> SearchAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<PagedDto<AdSummaryDto>>($"/api/ads?q={Uri.EscapeDataString(query)}"))!.Items;

    // One compromised admin account must not be able to lock the other admins out
    // (for example by demoting them first and banning them afterwards).
    [Fact]
    public async Task Admins_cannot_ban_delete_or_demote_themselves_or_other_admins()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser otherAdmin = await factory.CreateUserAsync(Roles.Admin);

        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{admin.Id}/ban", new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{otherAdmin.Id}/ban", new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.DeleteAsync($"/api/admin/users/{otherAdmin.Id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.DeleteAsync($"/api/admin/users/{admin.Id}/roles/Admin")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.DeleteAsync($"/api/admin/users/{otherAdmin.Id}/roles/Admin")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.PutAsync($"/api/admin/users/{otherAdmin.Id}/roles/Premium", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // The other admin is untouched and still signed in.
        var me = await (await otherAdmin.Client.GetAsync("/api/auth/me")).ReadAsync<MeDto>();
        me.Roles.ShouldContain(Roles.Admin);
    }

    [Fact]
    public async Task Granting_premium_takes_effect_after_signing_in_again()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();

        (await admin.Client.PutAsync($"/api/admin/users/{seller.Id}/roles/premium", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The role change rotated the security stamp, so the old session (with old role claims) ended.
        (await seller.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var (client, _) = await factory.CreateBearerClientAsync(seller.UserName);
        var me = await (await client.GetAsync("/api/auth/me")).ReadAsync<MeDto>();
        me.Roles.ShouldContain("Premium");
        me.MaxAds.ShouldBe(Roles.PremiumMaxAds);
    }

    [Fact]
    public async Task Unknown_roles_are_rejected()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();

        (await admin.Client.PutAsync($"/api/admin/users/{seller.Id}/roles/SuperUser", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deleting_a_user_removes_their_ads_and_files()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        (await admin.Client.DeleteAsync($"/api/admin/users/{seller.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await factory.CreateClient().GetAsync(ad.Images[0].Url)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await seller.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Two_admins_deciding_a_report_at_once_cannot_both_win()
    {
        TestUser first = await factory.CreateUserAsync(Roles.Admin);
        TestUser second = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();
        TestUser scammer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await scammer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Pay first" });
        await seller.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{scammer.UserName}/report", new { reason = "Scam", description = "Wants the money before meeting." });
        var reports = await (await first.Client.GetAsync($"/api/admin/reports?reportedUserId={scammer.Id}")).ReadAsync<PagedDto<ReportDto>>();
        int id = reports.Items.Single().Id;

        HttpResponseMessage[] answers = await Task.WhenAll(
            first.Client.PostAsJsonAsync($"/api/admin/reports/{id}/resolve", new { action = "Banned" }),
            second.Client.PostAsJsonAsync($"/api/admin/reports/{id}/resolve", new { action = "Dismissed" }));

        answers.Count(a => a.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);

        // The report says what happened to the user.
        var log = await (await first.Client.GetAsync($"/api/admin/reports/{id}/chat")).ReadAsync<ReportChatDto>();
        bool banned = answers[0].StatusCode == HttpStatusCode.NoContent;
        log.Report.ActionTaken.ShouldBe(banned ? "Banned" : "Dismissed");
        (await scammer.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(banned ? HttpStatusCode.Forbidden : HttpStatusCode.OK);
    }

    [Fact]
    public async Task Admin_reads_a_reported_chat_and_resolves_it_with_a_ban()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();
        TestUser scammer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await scammer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Pay me via gift cards" });
        await seller.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{scammer.UserName}/report", new { reason = "Scam", description = "Wants payment in gift cards before meeting." });

        var reports = await (await admin.Client.GetAsync("/api/admin/reports?status=Pending")).ReadAsync<PagedDto<ReportDto>>();
        ReportDto report = reports.Items.Single(r => r.ReportedUserName == scammer.UserName);

        var log = await (await admin.Client.GetAsync($"/api/admin/reports/{report.Id}/chat")).ReadAsync<ReportChatDto>();
        log.Messages.Single().Body.ShouldBe("Pay me via gift cards");

        (await admin.Client.PostAsJsonAsync($"/api/admin/reports/{report.Id}/resolve", new { action = "Banned" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.Client.PostAsJsonAsync($"/api/admin/reports/{report.Id}/resolve", new { action = "Dismissed" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await scammer.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task User_list_can_be_searched_and_filtered()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser premium = await factory.CreateUserAsync(Roles.Premium);

        var byName = await (await admin.Client.GetAsync($"/api/admin/users?search={premium.UserName}")).ReadAsync<PagedDto<AdminUserDto>>();
        var byRole = await (await admin.Client.GetAsync("/api/admin/users?role=premium&pageSize=100")).ReadAsync<PagedDto<AdminUserDto>>();

        byName.Items.Single().Roles.ShouldBe(["Premium", "Seller"]);
        byRole.Items.ShouldContain(u => u.Id == premium.Id);
        byRole.Items.ShouldAllBe(u => u.Roles.Contains("Premium"));
    }
}
