using System.Runtime.CompilerServices;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Marketplace.Api.IntegrationTests.Infrastructure;

// One Postgres container for the whole test run (starting one takes a few seconds).
// Every ApiFactory gets its own empty database inside it, so test classes never see each other's data.
public static class SharedPostgres
{
    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(async () =>
    {
        // Same image as docker-compose.yml, so tests run against the production database version.
        // Test classes run in parallel, each with its own API and connection pool: the default limit of
        // 100 connections ran out under load and requests failed with "too many clients already".
        var container = new PostgreSqlBuilder("postgres:18.7").WithCommand("-c", "max_connections=400").Build();
        await container.StartAsync();
        return container;
    });

    public static async Task<string> CreateDatabaseAsync()
    {
        var container = await Container.Value;
        string name = "test_" + Guid.NewGuid().ToString("N");

        await using (var connection = new NpgsqlConnection(container.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        // A small pool per API instance (the default is 100): tests need few connections at a time.
        return new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = name, MaxPoolSize = 20 }.ConnectionString;
    }
}

internal static class TestSetup
{
    // Runs before any test: the developer's own .env file must not leak into tests.
    [ModuleInitializer]
    internal static void SkipDotEnv() => Environment.SetEnvironmentVariable("MARKETPLACE_SKIP_DOTENV", "1");
}
