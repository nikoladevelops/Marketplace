using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Auth;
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

        var duplicate = await client.RegisterAsync(existing.UserName, "other@example.com", ApiFactory.Password);
        var weak = await client.RegisterAsync("weakling", "weak@example.com", "abcdefgh");
        var badName = await client.RegisterAsync("<script>", "x@example.com", ApiFactory.Password);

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

        var sameEmail = await client.RegisterAsync("newperson1", existing.Email.ToUpperInvariant(), ApiFactory.Password);
        var sameName = await client.RegisterAsync(existing.UserName.ToUpperInvariant(), "newperson2@example.com", ApiFactory.Password);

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

        var response = await client.RegisterAsync("sneaky", "sneaky@example.com", ApiFactory.Password, new Dictionary<string, object?>
        {
            ["roles"] = new[] { Roles.Admin },
            ["status"] = "Active",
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

    // User names are public (they are on every ad). A hard lockout after N wrong passwords would let
    // anyone lock every seller out. Instead, after 3 failures the login needs a solved proof-of-work
    // challenge: password guessing becomes slow, but the real owner can always get in.
    [Fact]
    public async Task After_three_wrong_passwords_a_challenge_is_required_but_the_owner_is_never_locked_out()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        for (int i = 0; i < 10; i++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = "Wrong-Passw0rd!" });
        }

        var withoutProof = await client.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password });
        var wrongPasswordWithProof = await client.PostAsJsonAsync("/api/auth/login",
            new { login = user.UserName, password = "Wrong-Passw0rd!", proof = await client.SolveChallengeAsync() });
        var withProof = await client.PostAsJsonAsync("/api/auth/login",
            new { login = user.UserName, password = ApiFactory.Password, proof = await client.SolveChallengeAsync() });

        withoutProof.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        (await withoutProof.ProblemCodeAsync()).ShouldBe("challenge_required");
        wrongPasswordWithProof.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withProof.StatusCode.ShouldBe(HttpStatusCode.OK);

        // A successful login resets the counter.
        (await client.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // Registering is the entry point for spam bots, so every registration costs the client
    // a second or two of computing (a proof-of-work challenge, like ALTCHA).
    [Fact]
    public async Task Registration_needs_a_solved_challenge_that_can_only_be_used_once()
    {
        HttpClient client = factory.CreateClient();
        ProofDto proof = await client.SolveChallengeAsync();

        var withoutProof = await client.PostAsJsonAsync("/api/auth/register", new { userName = "botuser1", email = "bot1@example.com", password = ApiFactory.Password });
        var wrongNumber = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = "botuser2", email = "bot2@example.com", password = ApiFactory.Password, proof = proof with { Number = proof.Number + 1 } });
        var forgedToken = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = "botuser3", email = "bot3@example.com", password = ApiFactory.Password, proof = proof with { Token = proof.Token[..^4] + "AAAA" } });
        var solved = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = "realuser1", email = "real1@example.com", password = ApiFactory.Password, proof });
        var replayed = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = "botuser4", email = "bot4@example.com", password = ApiFactory.Password, proof });

        withoutProof.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        wrongNumber.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        forgedToken.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        solved.StatusCode.ShouldBe(HttpStatusCode.Created);
        replayed.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
    }

    [Fact]
    public async Task A_challenge_cannot_be_used_once_it_has_expired()
    {
        HttpClient client = factory.CreateClient();
        ProofDto proof = await client.SolveChallengeAsync();
        factory.Time.Advance(TimeSpan.FromMinutes(11)); // safe: tokens and cookies of this class's API live longer

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { userName = "slowuser1", email = "slow1@example.com", password = ApiFactory.Password, proof });

        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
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

    // "Suspended" is only for the right password. Otherwise anyone could type an email with any password
    // and learn that it belongs to an account (a suspended one), and guesses would never need the check.
    [Fact]
    public async Task A_wrong_password_on_a_suspended_account_looks_like_any_wrong_password()
    {
        TestUser user = await factory.CreateUserAsync();
        await BanAsync(user.Id);
        HttpClient client = factory.CreateClient();

        for (int i = 0; i < AuthEndpoints.FailedLoginsBeforeChallenge; i++)
        {
            var wrong = await client.PostAsJsonAsync("/api/auth/login", new { login = user.Email, password = "Wrong-password-1" });

            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await wrong.ProblemCodeAsync()).ShouldBe("invalid_credentials");
        }

        var next = await client.PostAsJsonAsync("/api/auth/login", new { login = user.Email, password = "Wrong-password-1" });

        next.StatusCode.ShouldBe((HttpStatusCode)428);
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
