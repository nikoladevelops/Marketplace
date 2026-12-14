using Marketplace.Api.Features.Auth;

namespace Marketplace.Api.IntegrationTests;

// Wrong passwords are counted in memory, per login. Random logins sent from many
// addresses must not make that memory grow without end.
public sealed class LoginFailuresTests
{
    [Fact]
    public void Counts_per_login_ignoring_case()
    {
        using var failures = new LoginFailures();

        failures.Add("Nobody@Example.com");
        failures.Add("nobody@example.com");

        failures.Count("NOBODY@example.com").ShouldBe(2);
        failures.Count("someone@example.com").ShouldBe(0);
    }

    [Fact]
    public void A_successful_sign_in_resets_the_count()
    {
        using var failures = new LoginFailures();
        failures.Add("anna");
        failures.Add("anna");

        failures.Reset("ANNA");

        failures.Count("anna").ShouldBe(0);
    }

    [Fact]
    public void Keeps_at_most_its_limit_of_logins()
    {
        using var failures = new LoginFailures(maxLogins: 100);

        for (int i = 0; i < 10_000; i++)
        {
            failures.Add($"random{i}@example.com");
        }

        failures.TrackedLogins.ShouldBeLessThanOrEqualTo(100);
    }
}
