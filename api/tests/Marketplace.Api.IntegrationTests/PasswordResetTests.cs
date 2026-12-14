using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.IntegrationTests;

// "Forgot your password?": a link by email, valid for an hour and only once.
public sealed partial class PasswordResetTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string NewPassword = "Brand-N3w-Passw0rd!";

    private static async Task<HttpResponseMessage> ForgotAsync(HttpClient client, string email, bool withProof = true) =>
        await client.PostAsJsonAsync("/api/auth/forgot-password",
            new { email, proof = withProof ? await client.SolveChallengeAsync() : null });

    private static (string Email, string Token) ReadLink(string body)
    {
        Match link = LinkPattern().Match(body);
        link.Success.ShouldBeTrue($"no reset link in: {body}");
        var query = QueryHelpers.ParseQuery(new Uri(WebUtility.HtmlDecode(link.Value)).Query);
        return (query["email"]!, query["token"]!);
    }

    [Fact]
    public async Task The_emailed_link_sets_a_new_password_once_and_ends_every_session()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient visitor = factory.CreateClient();

        (await ForgotAsync(visitor, user.Email)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var mail = await factory.Mail.WaitForAsync(user.Email);
        var (email, token) = ReadLink(mail.Text);

        var reset = await visitor.PostAsJsonAsync("/api/auth/reset-password", new { email, token, newPassword = NewPassword });

        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await user.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized); // old session ended
        (await visitor.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = NewPassword })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await visitor.PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var again = await visitor.PostAsJsonAsync("/api/auth/reset-password", new { email, token, newPassword = "Another-Passw0rd!" });
        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).ShouldContain("invalid or has expired");
    }

    // Nobody may learn whether an email is registered from this form.
    [Fact]
    public async Task An_unknown_email_gets_the_same_answer_and_no_email_is_sent()
    {
        TestUser user = await factory.CreateUserAsync();
        string unknown = $"nobody{Guid.NewGuid():N}@example.com";
        HttpClient visitor = factory.CreateClient();

        var forKnown = await ForgotAsync(visitor, user.Email);
        var forUnknown = await ForgotAsync(visitor, unknown);

        forUnknown.StatusCode.ShouldBe(forKnown.StatusCode);
        (await forUnknown.Content.ReadAsStringAsync()).ShouldBe(await forKnown.Content.ReadAsStringAsync());
        await factory.Mail.WaitForAsync(user.Email);
        factory.Mail.SentTo(unknown).ShouldBeEmpty();
    }

    // A forged Host header must not turn the link into one to the attacker's site.
    [Fact]
    public async Task The_link_always_points_to_the_configured_site()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient visitor = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/forgot-password")
        {
            Content = JsonContent.Create(new { email = user.Email, proof = await visitor.SolveChallengeAsync() }),
        };
        request.Headers.Host = "evil.example";
        request.Headers.Add("X-Forwarded-Host", "evil.example");

        (await visitor.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var mail = await factory.Mail.WaitForAsync(user.Email);

        LinkPattern().Match(mail.Html).Value.ShouldStartWith("https://market.example.com/reset-password?");
        mail.Text.ShouldNotContain("evil.example");
        mail.Html.ShouldNotContain("evil.example");
    }

    [Fact]
    public async Task One_mailbox_gets_at_most_one_email_every_few_minutes()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient visitor = factory.CreateClient();

        for (int i = 0; i < 3; i++)
        {
            (await ForgotAsync(visitor, user.Email)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        await factory.Mail.WaitForAsync(user.Email);
        await Task.Delay(200);
        factory.Mail.SentTo(user.Email).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Asking_for_a_link_needs_the_security_check()
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await ForgotAsync(factory.CreateClient(), user.Email, withProof: false);

        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        (await response.ProblemCodeAsync()).ShouldBe("challenge_required");
    }

    [Fact]
    public async Task The_email_is_in_the_language_of_the_person_who_asked()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient visitor = factory.CreateClient();
        visitor.DefaultRequestHeaders.AcceptLanguage.ParseAdd("bg");

        await ForgotAsync(visitor, user.Email);
        var mail = await factory.Mail.WaitForAsync(user.Email);

        mail.Subject.ShouldBe("Нова парола за Marketplace");
        mail.Html.ShouldContain("Задайте нова парола");
    }

    [Theory]
    [InlineData("not-base64-%%%")]
    [InlineData("")]
    [InlineData("Q2ZESjhBQUFB")]
    public async Task A_wrong_or_broken_token_is_refused(string token)
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password",
            new { email = user.Email, token, newPassword = NewPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = user.UserName, password = ApiFactory.Password }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_new_password_must_follow_the_password_rules()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient visitor = factory.CreateClient();
        await ForgotAsync(visitor, user.Email);
        var (email, token) = ReadLink((await factory.Mail.WaitForAsync(user.Email)).Text);

        var response = await visitor.PostAsJsonAsync("/api/auth/reset-password", new { email, token, newPassword = "aaaaaaaa" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("newPassword");
    }

    // Identity's reset tokens read the system clock, so the test clock cannot age one: the configured
    // lifetime is checked instead (Identity's default would be a whole day).
    [Fact]
    public void A_link_works_for_one_hour()
    {
        var options = factory.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value;

        options.TokenLifespan.ShouldBe(TimeSpan.FromHours(1));
    }

    [GeneratedRegex(@"https://[^\s""<>]+/reset-password\?[^\s""<>]+")]
    private static partial Regex LinkPattern();
}

// A site without a mail server says so, instead of pretending to send an email.
public sealed class NoEmailFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings) => settings["Email:SmtpHost"] = "";
}

public sealed class PasswordResetWithoutEmailTests(NoEmailFactory factory) : IClassFixture<NoEmailFactory>
{
    [Fact]
    public async Task Forgot_password_explains_that_email_is_not_set_up()
    {
        HttpClient visitor = factory.CreateClient();

        var response = await visitor.PostAsJsonAsync("/api/auth/forgot-password", new { email = "anna@example.com" });

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.ProblemCodeAsync()).ShouldBe("email_unavailable");
    }
}
