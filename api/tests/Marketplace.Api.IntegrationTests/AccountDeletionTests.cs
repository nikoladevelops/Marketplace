using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.IntegrationTests;

// People can delete their own account (GDPR): with their password, and with everything they wrote.
public sealed class AccountDeletionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> DeleteMeAsync(HttpClient client, string password) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me") { Content = JsonContent.Create(new { password }) });

    private int FileCount() => Directory.Exists(factory.StoragePath)
        ? Directory.EnumerateFiles(factory.StoragePath, "*", SearchOption.AllDirectories).Count()
        : 0;

    [Fact]
    public async Task A_user_deletes_their_account_with_ads_photos_and_avatar()
    {
        TestUser user = await factory.CreateUserAsync();
        int filesBefore = FileCount();
        AdDto ad = await user.Client.CreateAdAsync();
        await user.Client.UploadImageAsync(); // an unused upload
        (await user.Client.PutAsync("/api/me/avatar", TestData.ImageForm(TestData.Png))).EnsureSuccessStatusCode();
        FileCount().ShouldBe(filesBefore + 3);

        var response = await DeleteMeAsync(user.Client, ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("marketplace_session=;"));
        FileCount().ShouldBe(filesBefore);
        (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await factory.CreateClient().GetAsync($"/api/users/{user.UserName}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await user.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password });
        login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_wrong_password_deletes_nothing()
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await DeleteMeAsync(user.Client, "Wrong-Passw0rd!");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("password");
        (await user.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // Otherwise the last admin could leave the site without anyone to moderate it.
    [Fact]
    public async Task An_admin_cannot_delete_their_own_account()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);

        var response = await DeleteMeAsync(admin.Client, ApiFactory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.ProblemCodeAsync()).ShouldBe("admin_account");
    }

    // The chat partner keeps the conversation list working; the deleted user's messages go with them.
    [Fact]
    public async Task The_chat_partner_is_not_left_with_broken_conversations()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        (await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Still available?" })).EnsureSuccessStatusCode();

        (await DeleteMeAsync(buyer.Client, ApiFactory.Password)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await seller.Client.GetAsync("/api/chat/conversations")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await (await seller.Client.GetAsync("/api/chat/unread-count")).ReadAsync<UnreadDto>()).Count.ShouldBe(0);
        await factory.UseDbAsync(async db => (await db.ChatMessages.CountAsync(m => m.AdId == ad.Id)).ShouldBe(0));
    }

    // A suspended user could otherwise wipe the reports and messages an admin is looking at.
    [Fact]
    public async Task A_suspended_user_cannot_delete_their_account()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser user = await factory.CreateUserAsync();
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{user.Id}/ban", new { reason = "Scam" })).EnsureSuccessStatusCode();

        (await DeleteMeAsync(user.Client, ApiFactory.Password)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.GetAsync($"/api/users/{user.UserName}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
