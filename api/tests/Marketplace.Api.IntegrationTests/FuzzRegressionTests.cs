using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Marketplace.Api.IntegrationTests;

// Bugs found by fuzzing the running API and driving the web app in a browser, kept fixed here.
public sealed class FuzzRegressionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // "क़" (Devanagari QA) passes the length check as one character, but Unicode normalization
    // (NFC) turns it into two. A full-length text then no longer fit its database column: a 500.
    private static string Growing(int length) => new('क़', length);

    // ---------------------------------------------------------------- texts that grow when cleaned

    [Theory]
    [InlineData("title", Ad.TitleMax)]
    [InlineData("description", Ad.DescriptionMax)]
    [InlineData("location", Ad.LocationMax)]
    public async Task An_ad_text_that_grows_when_normalized_is_a_validation_error(string field, int length)
    {
        TestUser seller = await factory.CreateUserAsync();
        AdRequest ad = TestData.NewAd(await seller.Client.UploadImageAsync());
        ad = field switch
        {
            "title" => ad with { Title = Growing(length) },
            "description" => ad with { Description = Growing(length) },
            _ => ad with { Location = Growing(length) },
        };

        var response = await seller.Client.PostAsJsonAsync("/api/ads", ad);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadAsStringAsync()).ShouldContain("too long");
    }

    [Fact]
    public async Task A_profile_description_that_grows_when_normalized_is_a_validation_error()
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await user.Client.PutAsJsonAsync("/api/me/profile",
            new { description = Growing(AppUser.DescriptionMax), phoneNumber = (string?)null, showPhone = false, showEmail = false });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("description");
    }

    [Fact]
    public async Task A_report_that_grows_when_normalized_is_a_validation_error()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Is it still available?" });

        var response = await seller.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{buyer.UserName}/report",
            new { reason = "Spam", description = Growing(ChatReport.DescriptionMax) });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_ban_reason_that_grows_when_normalized_is_a_validation_error()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser target = await factory.CreateUserAsync();

        var response = await admin.Client.PostAsJsonAsync($"/api/admin/users/{target.Id}/ban", new { reason = Growing(AppUser.BanReasonMax) });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await target.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK); // not banned
    }

    // ---------------------------------------------------------------- admin

    [Fact]
    public async Task A_ban_needs_no_body()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser target = await factory.CreateUserAsync();

        (await admin.Client.PostAsync($"/api/admin/users/{target.Id}/ban", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // Admins cannot act on other admins, so a suspended admin could never be unsuspended through the API.
    [Fact]
    public async Task A_suspended_account_cannot_be_made_an_admin()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser target = await factory.CreateUserAsync();
        await admin.Client.PostAsync($"/api/admin/users/{target.Id}/ban", null);

        var promote = await admin.Client.PutAsync($"/api/admin/users/{target.Id}/roles/Admin", null);

        promote.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await promote.ProblemCodeAsync()).ShouldBe("target_banned");
        (await admin.Client.PostAsync($"/api/admin/users/{target.Id}/unban", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---------------------------------------------------------------- ended sessions

    // "Log out everywhere" on one device used to leave every other browser stuck: its cookie made every
    // request a 401, the ad list and the sign-in form included, until the cookie expired after two weeks.
    [Fact]
    public async Task A_browser_whose_session_ended_elsewhere_can_still_browse_and_sign_in()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient otherBrowser = factory.CreateClient();
        (await otherBrowser.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = user.UserName, password = ApiFactory.Password }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        (await user.Client.PostAsync("/api/auth/logout-everywhere", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var me = await otherBrowser.GetAsync("/api/auth/me");
        me.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await me.ProblemCodeAsync()).ShouldBe("session_invalid");

        (await otherBrowser.GetAsync("/api/ads")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await otherBrowser.GetAsync("/api/auth/challenge")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await otherBrowser.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = user.UserName, password = ApiFactory.Password }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await otherBrowser.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // Changing the password renews this browser's cookie. A request that had already left with the old
    // cookie used to answer with "delete the cookie", which removed the renewed one: the user who had
    // just changed their password found themselves signed out.
    [Fact]
    public async Task A_late_request_with_the_old_cookie_does_not_undo_a_password_change()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient browser = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var login = await browser.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = user.UserName, password = ApiFactory.Password });
        string oldCookie = SessionCookie(login);

        var changed = await browser.SendAsync(WithCookie(HttpMethod.Post, "/api/me/password", oldCookie,
            JsonContent.Create(new { currentPassword = ApiFactory.Password, newPassword = "An0ther-Passw0rd!" })));
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        string renewedCookie = SessionCookie(changed);

        var late = await browser.SendAsync(WithCookie(HttpMethod.Get, "/api/auth/me", oldCookie));
        late.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        late.Headers.Contains("Set-Cookie").ShouldBeFalse();

        (await browser.SendAsync(WithCookie(HttpMethod.Get, "/api/auth/me", renewedCookie))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static string SessionCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("marketplace_session=")).Split(';')[0];

    private static HttpRequestMessage WithCookie(HttpMethod method, string url, string cookie, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add("Cookie", cookie);
        return request;
    }

    [Fact]
    public async Task A_stale_bearer_token_still_reads_public_pages_but_not_private_ones()
    {
        TestUser user = await factory.CreateUserAsync();
        var (bearer, _) = await factory.CreateBearerClientAsync(user.UserName);

        await user.Client.PostAsync("/api/auth/logout-everywhere", null);

        (await bearer.GetAsync("/api/ads")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await bearer.GetAsync("/api/chat/conversations")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---------------------------------------------------------------- language

    // Errors without a detail of their own (an unknown address, a wrong content type) show their title.
    [Fact]
    public async Task Standard_error_titles_are_translated()
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("bg");

        var response = await client.GetAsync("/api/does-not-exist");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain("Не е намерено");
    }
}
