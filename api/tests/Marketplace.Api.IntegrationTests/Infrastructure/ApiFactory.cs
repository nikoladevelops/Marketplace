using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Marketplace.Api.IntegrationTests.Infrastructure;

// Runs the real API in memory (no network port) against a fresh database.
// xUnit creates one per test class (IClassFixture<ApiFactory>) and shares it between that class's tests.
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "Test-Passw0rd!";

    private string _connectionString = "";

    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), "marketplace-tests", Guid.NewGuid().ToString("N"));
    public FakeChatClient Ai { get; } = new();
    public FakeMailer Mail { get; } = new();

    // The API's clock. Tests can move it, e.g. to let a challenge expire. It starts at the real time.
    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public async ValueTask InitializeAsync() => _connectionString = await SharedPostgres.CreateDatabaseAsync();

    // "Testing" is not "Development": no dev users are seeded.
    protected virtual string Environment => "Testing";

    // Subclasses change settings here, e.g. to test rate limiting with a low limit.
    protected virtual void AddSettings(IDictionary<string, string?> settings)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Marketplace"] = _connectionString,
            ["Database:MigrateOnStartup"] = "true",
            ["Storage:RootPath"] = StoragePath,
            // The proof-of-work challenge takes milliseconds instead of a second.
            ["Challenge:MaxNumber"] = "1000",
            ["RateLimits:AuthPerMinute"] = "10000",
            ["RateLimits:RegistrationsPerHour"] = "10000",
            ["RateLimits:UploadsPerMinute"] = "10000",
            ["RateLimits:AiPerMinute"] = "10000",
            ["RateLimits:MessagesPerMinute"] = "10000",
            ["RateLimits:ChatActionsPerMinute"] = "10000",
            ["RateLimits:SearchesPerMinute"] = "10000",
            ["RateLimits:ContactRevealsPerHour"] = "10000",
            ["RateLimits:AdsPerHour"] = "10000",
            ["RateLimits:EditsPerMinute"] = "10000",
            ["Ai:Endpoint"] = "http://fake-ai.invalid/v1",
            ["Ai:Model"] = "fake",
            ["Email:SmtpHost"] = "smtp.invalid",
            ["Email:From"] = "Marketplace <no-reply@example.com>",
            ["Email:SiteUrl"] = "https://market.example.com",
        };

        AddSettings(settings);

        builder.UseEnvironment(Environment);

        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IChatClient>(Ai);
            services.AddSingleton<IMailer>(Mail);
            services.AddSingleton<TimeProvider>(Time);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (Directory.Exists(StoragePath))
        {
            Directory.Delete(StoragePath, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    // ---------- helpers for tests ----------

    public T Service<T>(IServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    public async Task<AppDbContext> UseDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
        return db;
    }

    // Registers a new account with a unique name, optionally gives it extra roles,
    // and returns a client that is signed in with a cookie (like the React app).
    public async Task<TestUser> CreateUserAsync(string? role = null, string? phone = null, bool showPhone = false)
    {
        string userName = "u" + Guid.NewGuid().ToString("N")[..10];
        string email = $"{userName}@example.com";
        HttpClient client = CreateClient();

        var register = await client.RegisterAsync(userName, email, Password);
        register.StatusCode.ShouldBe(HttpStatusCode.Created, await register.Content.ReadAsStringAsync());

        string id;

        using (var scope = Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            AppUser user = (await users.FindByNameAsync(userName))!;
            id = user.Id;

            if (role is not null)
            {
                (await users.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();
            }

            if (phone is not null)
            {
                user.PhoneNumber = phone;
                user.ShowPhone = showPhone;
                await users.UpdateAsync(user);
            }
        }

        var login = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = userName, password = Password });
        login.StatusCode.ShouldBe(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());

        return new TestUser(id, userName, email, client);
    }

    // Signs in with a bearer token (like the mobile app).
    public async Task<(HttpClient Client, TokenResponse Tokens)> CreateBearerClientAsync(string login, string password = Password)
    {
        HttpClient client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { login, password });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        TokenResponse tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>())!;

        HttpClient authed = CreateClient();
        authed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return (authed, tokens);
    }
}

public sealed record TestUser(string Id, string UserName, string Email, HttpClient Client);

public sealed record TokenResponse(string TokenType, string AccessToken, int ExpiresIn, string RefreshToken);
