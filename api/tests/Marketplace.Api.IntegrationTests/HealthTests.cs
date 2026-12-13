using System.Net;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

public sealed class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_returns_200_when_the_database_is_reachable()
    {
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }

    [Fact]
    public async Task OpenApi_document_lists_the_endpoints()
    {
        using HttpClient client = factory.CreateClient();

        string json = await client.GetStringAsync("/openapi/v1.json");

        json.ShouldContain("/api/ads");
        json.ShouldContain("/api/auth/login");
    }
}
