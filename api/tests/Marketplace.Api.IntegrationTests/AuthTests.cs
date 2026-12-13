using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Api.IntegrationTests;

public sealed class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Register_creates_a_seller_and_cookie_login_works()
    {
        TestUser user = await factory.CreateUserAsync();

        var me = await (await user.Client.GetAsync("/api/auth/me")).ReadAsync<MeDto>();

        me.UserName.ShouldBe(user.UserName);
        me.Roles.ShouldBe(["Seller"]);
        me.MaxAds.ShouldBe(Roles.SellerMaxAds);
    }

    [Fact]
    public async Task Session_cookie_is_HttpOnly_and_SameSite()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient(new() { HandleCookies = false });

        var response = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = user.UserName, password = ApiFactory.Password });

        string cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("marketplace_session="));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=lax", Case.Insensitive);
    }

    [Fact]
    public async Task Login_by_email_with_bearer_token_works()
    {
        TestUser user = await factory.CreateUserAsync();

        var (client, tokens) = await factory.CreateBearerClientAsync(user.Email);

        tokens.TokenType.ShouldBe("Bearer");
        (await client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Duplicate_user_name_and_weak_password_are_rejected()
    {
        TestUser existing = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        var duplicate = await client.PostAsJsonAsync("/api/auth/register", new { userName = existing.UserName, email = "other@example.com", password = ApiFactory.Password });
        var weak = await client.PostAsJsonAsync("/api/auth/register", new { userName = "weakling", email = "weak@example.com", password = "abcdefgh" });
        var badName = await client.PostAsJsonAsync("/api/auth/register", new { userName = "<script>", email = "x@example.com", password = ApiFactory.Password });

        duplicate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await duplicate.Content.ReadAsStringAsync()).ShouldContain("userName");
        weak.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await weak.Content.ReadAsStringAsync()).ShouldContain("password");
        badName.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_email_or_user_name_that_is_already_taken_is_rejected_in_any_letter_case()
    {
        TestUser existing = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        var sameEmail = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = "newperson1", email = existing.Email.ToUpperInvariant(), password = ApiFactory.Password });
        var sameName = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = existing.UserName.ToUpperInvariant(), email = "newperson2@example.com", password = ApiFactory.Password });

        sameEmail.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await sameEmail.Content.ReadAsStringAsync()).ShouldContain("email");
        sameName.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await sameName.Content.ReadAsStringAsync()).ShouldContain("userName");

        // The original account still signs in with its own password.
        (await client.PostAsJsonAsync("/api/auth/login", new { login = existing.Email, password = ApiFactory.Password })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Registration_ignores_roles_sent_by_the_client()
    {
        HttpClient client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            userName = "sneaky",
            email = "sneaky@example.com",
            password = ApiFactory.Password,
            roles = new[] { Roles.Admin },
            status = "Active",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.ReadAsync<MeDto>()).Roles.ShouldBe([Roles.Seller]);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_answer()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        var wrongPassword = await client.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = "Wrong-Passw0rd!" });
        var unknownUser = await client.PostAsJsonAsync("/api/auth/login", new { login = "nobody-here", password = "Wrong-Passw0rd!" });

        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await wrongPassword.ProblemCodeAsync()).ShouldBe("invalid_credentials");
        (await unknownUser.ProblemCodeAsync()).ShouldBe("invalid_credentials");
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        for (int i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = "Wrong-Passw0rd!" });
        }

        var correct = await client.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password });

        correct.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await correct.ProblemCodeAsync()).ShouldBe("locked_out");
    }

    [Fact]
    public async Task Protected_endpoints_return_401_without_a_session_and_never_redirect()
    {
        HttpClient client = factory.CreateClient(new() { AllowAutoRedirect = false });

        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.Location.ShouldBeNull();
    }

    [Fact]
    public async Task Forged_bearer_token_is_rejected()
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "CfDJ8-not-a-real-token");

        (await client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Banned_user_cannot_log_in()
    {
        TestUser user = await factory.CreateUserAsync();
        await BanAsync(user.Id);

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.ProblemCodeAsync()).ShouldBe("account_banned");
    }

    [Fact]
    public async Task Ban_ends_existing_cookie_and_bearer_sessions_immediately()
    {
        TestUser user = await factory.CreateUserAsync();
        var (bearer, _) = await factory.CreateBearerClientAsync(user.UserName);

        await BanAsync(user.Id);

        var cookieResponse = await user.Client.GetAsync("/api/auth/me");
        var bearerResponse = await bearer.GetAsync("/api/auth/me");

        cookieResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cookieResponse.ProblemCodeAsync()).ShouldBe("account_banned");
        bearerResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Refresh_token_gives_a_new_access_token_but_not_after_a_ban()
    {
        TestUser user = await factory.CreateUserAsync();
        var (_, tokens) = await factory.CreateBearerClientAsync(user.UserName);
        HttpClient client = factory.CreateClient();

        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);

        await BanAsync(user.Id);

        var afterBan = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });
        afterBan.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_everywhere_revokes_all_tokens()
    {
        TestUser user = await factory.CreateUserAsync();
        var (bearer, _) = await factory.CreateBearerClientAsync(user.UserName);

        (await user.Client.PostAsync("/api/auth/logout-everywhere", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await bearer.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_clears_the_cookie()
    {
        TestUser user = await factory.CreateUserAsync();

        await user.Client.PostAsync("/api/auth/logout", null);

        (await user.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changing_the_password_keeps_this_session_but_ends_others()
    {
        TestUser user = await factory.CreateUserAsync();
        var (otherDevice, _) = await factory.CreateBearerClientAsync(user.UserName);

        var change = await user.Client.PostAsJsonAsync("/api/me/password", new { currentPassword = ApiFactory.Password, newPassword = "New-Passw0rd!" });

        change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await user.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await otherDevice.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task BanAsync(string userId)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        AppUser user = (await users.FindByIdAsync(userId))!;
        user.Status = AccountStatus.Banned;
        await users.UpdateSecurityStampAsync(user);
    }
}

// A separate API instance with a low limit, so only this test trips the rate limiter.
public sealed class LowRateLimitFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings) => settings["RateLimits:AuthPerMinute"] = "3";
}

public sealed class RateLimitTests(LowRateLimitFactory factory) : IClassFixture<LowRateLimitFactory>
{
    [Fact]
    public async Task Login_attempts_are_rate_limited()
    {
        HttpClient client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            var response = await client.PostAsJsonAsync("/api/auth/login", new { login = "someone", password = "Whatever-1!" });
            statuses.Add(response.StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.Unauthorized);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }
}
