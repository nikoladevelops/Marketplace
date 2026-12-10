using System.Net;

namespace Marketplace.Api.IntegrationTests;

public sealed class HealthTests(MarketplaceApiFactory factory) : IClassFixture<MarketplaceApiFactory>
{
    [Fact]
    public async Task Health_returns_200_when_the_database_is_reachable()
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }
}
