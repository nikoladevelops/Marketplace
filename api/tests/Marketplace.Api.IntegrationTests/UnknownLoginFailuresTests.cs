using Marketplace.Api.Features.Auth;

namespace Marketplace.Api.IntegrationTests;

// Wrong passwords for logins without an account are counted in memory. Random logins sent from many
// addresses must not make that memory grow without end.
public sealed class UnknownLoginFailuresTests
{
    [Fact]
    public void Counts_per_login_ignoring_case()
    {
        using var failures = new UnknownLoginFailures();

        failures.Add("Nobody@Example.com");
        failures.Add("nobody@example.com");

        failures.Count("NOBODY@example.com").ShouldBe(2);
        failures.Count("someone@example.com").ShouldBe(0);
    }

    [Fact]
    public void Keeps_at_most_its_limit_of_logins()
    {
        using var failures = new UnknownLoginFailures(maxLogins: 100);

        for (int i = 0; i < 10_000; i++)
        {
            failures.Add($"random{i}@example.com");
        }

        failures.TrackedLogins.ShouldBeLessThanOrEqualTo(100);
    }
}
