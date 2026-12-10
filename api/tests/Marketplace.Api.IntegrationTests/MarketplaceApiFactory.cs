using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace Marketplace.Api.IntegrationTests;

// Starts one throwaway Postgres container, then runs the real API in memory against it.
// xUnit creates this once and shares it with every test class that asks for it.
public sealed class MarketplaceApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Same image as docker-compose.yml, so tests run against the production database version.
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7").Build();

    public async ValueTask InitializeAsync() => await _postgres.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Overrides the dev connection string from appsettings.Development.json.
        builder.UseSetting("ConnectionStrings:Marketplace", _postgres.GetConnectionString());
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
