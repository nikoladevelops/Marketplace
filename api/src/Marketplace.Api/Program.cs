using System.ClientModel;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Admin;
using Marketplace.Api.Features.Ads;
using Marketplace.Api.Features.Ai;
using Marketplace.Api.Features.Auth;
using Marketplace.Api.Features.Categories;
using Marketplace.Api.Features.Chat;
using Marketplace.Api.Features.Profiles;
using Marketplace.Api.Features.Saved;
using Marketplace.Api.Features.Recommendations;
using Marketplace.Api.Features.Uploads;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Cli;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Email;
using Marketplace.Api.Infrastructure.Errors;
using Marketplace.Api.Infrastructure.Localization;
using Marketplace.Api.Infrastructure.Seeding;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.FileProviders;
using Npgsql;
using OpenAI;
using Scalar.AspNetCore;

// "dotnet Marketplace.Api.dll healthcheck": Docker runs this inside the container to ask the running
// API whether it is healthy (the runtime image has no curl).
if (args is ["healthcheck"])
{
    string port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")?.Split(';')[0] ?? "8080";
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };

    try
    {
        return (await http.GetAsync($"http://localhost:{port}/health")).IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        return 1;
    }
}

// Optional git-ignored .env file at the repository root (see .env.example).
// NoClobber: real environment variables win over the file.
if (Environment.GetEnvironmentVariable("MARKETPLACE_SKIP_DOTENV") is null)
{
    DotNetEnv.Env.NoClobber().TraversePath().Load();
}

var builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString("Marketplace")
    ?? throw new InvalidOperationException("Connection string 'Marketplace' is missing.");

// ---------- Database ----------
// The fuzzy search operator "<%" compares against this setting (see AdQueries.MatchingText).
// Setting it per connection means the database itself needs no configuration.
var connection = new NpgsqlConnectionStringBuilder(connectionString);
connection.Options = $"{connection.Options} -c pg_trgm.word_similarity_threshold={AdQueries.FuzzyThreshold.ToString(CultureInfo.InvariantCulture)}".Trim();

// Pooled: contexts are reset and reused instead of created for every request.
builder.Services.AddDbContextPool<AppDbContext>(options => options.UseNpgsql(connection.ConnectionString));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<LoginFailures>();

// ---------- Email (password reset) ----------
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<IMailer, SmtpMailer>();
builder.Services.AddSingleton<EmailOutbox>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<EmailOutbox>());
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

// The keys that sign login cookies, tokens and challenges are stored in Postgres, so sessions survive
// restarts. In production, set DataProtection:CertificatePath (a .pfx) so they are stored encrypted:
// then a leaked database backup is not enough to forge a login.
var dataProtection = builder.Services.AddDataProtection().PersistKeysToDbContext<AppDbContext>().SetApplicationName("Marketplace");
string? keyCertificatePath = builder.Configuration["DataProtection:CertificatePath"];

if (!string.IsNullOrWhiteSpace(keyCertificatePath))
{
    dataProtection.ProtectKeysWithCertificate(
        X509CertificateLoader.LoadPkcs12FromFile(keyCertificatePath, builder.Configuration["DataProtection:CertificatePassword"]));
}

// ---------- HTTP basics ----------
// Every error response passes through here, so its messages can be translated (Accept-Language: bg).
builder.Services.AddExceptionHandler<ConflictExceptionHandler>();
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
// By default only Development throws for unreadable requests; elsewhere they got an empty 400.
// Throwing everywhere sends them all through BadRequestExceptionHandler: one clear answer in every environment.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx => Translations.Apply(ctx.ProblemDetails, ctx.HttpContext));
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)); // "Pending", never 0 or 99
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;      // numbers are numbers, never "12"
});
builder.Services.AddOpenApi();
builder.Services.AddAppRateLimiting(builder.Configuration);

// Request bodies are at most 1 MB. Only the upload endpoints allow more (WithRequestSizeLimit),
// so nobody can make the server read 30 MB JSON documents (Kestrel's default) into memory.
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = RequestLimits.DefaultBytes);

// Behind a reverse proxy (Caddy, nginx) the real client IP and scheme come from X-Forwarded-* headers.
// Anyone can send those headers, so they are only trusted from the proxy networks listed in
// ReverseProxy:TrustedNetworks (e.g. "172.18.0.0/16" for a Docker network). Without the list the
// headers are ignored, and a client cannot pretend to be someone else to dodge rate limits.
string[] trustedProxyNetworks = builder.Configuration.GetSection("ReverseProxy:TrustedNetworks").Get<string[]>() ?? [];
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Clear();

    foreach (string network in trustedProxyNetworks)
    {
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

// ---------- Identity: accounts, cookies, bearer tokens ----------
builder.Services
    .AddIdentityApiEndpoints<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_.-";
        o.Password.RequiredLength = 8;
        // No lockout: after a few wrong passwords the login asks for a proof-of-work challenge instead
        // (see AuthEndpoints.LoginAsync and LoginFailures).
        o.Lockout.AllowedForNewUsers = false;
    })
    .AddRoles<IdentityRole>()
    .AddSignInManager<AppSignInManager>()
    .AddEntityFrameworkStores<AppDbContext>();
// Password reset links work for an hour (Identity's default is a day).
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "marketplace_session";
    o.Cookie.HttpOnly = true;                       // JavaScript cannot read it (XSS cannot steal it)
    o.Cookie.SameSite = SameSiteMode.Lax;           // other sites cannot send it with POST/PUT/DELETE (CSRF)
    // Secure = only sent over HTTPS. Behind our own proxy the cookie follows the scheme the browser
    // really used (the proxy says so, and on a real domain Caddy sends everyone to HTTPS). In
    // production without a known proxy, it is always Secure.
    o.Cookie.SecurePolicy = builder.Environment.IsProduction() && trustedProxyNetworks.Length == 0
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;

    // An API answers 401/403; redirecting to a login page only makes sense for server-rendered sites.
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});

builder.Services.Configure<BearerTokenOptions>(IdentityConstants.BearerScheme, o =>
{
    o.BearerTokenExpiration = TimeSpan.FromMinutes(30);
    o.RefreshTokenExpiration = TimeSpan.FromDays(14);

    // Browsers cannot set headers on WebSocket connections, so SignalR sends the token in the query string.
    o.Events = new BearerTokenEvents
    {
        OnMessageReceived = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/hubs") && ctx.Request.Query["access_token"] is { Count: > 0 } token)
            {
                ctx.Token = token;
            }

            return Task.CompletedTask;
        },
    };
});

// ---------- Features ----------
builder.Services.Configure<ChallengeOptions>(builder.Configuration.GetSection("Challenge"));
builder.Services.AddSingleton<Challenges>();

builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();
builder.Services.AddSingleton<OrphanImageCleanup>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<OrphanImageCleanup>());

builder.Services.AddSignalR(o => o.MaximumReceiveMessageSize = 32 * 1024);
builder.Services.AddSingleton<ChatConnections>();
builder.Services.AddScoped<UserSessions>();
builder.Services.AddScoped<AccountDeletion>();
builder.Services.Configure<ChatLimits>(builder.Configuration.GetSection("Chat"));
builder.Services.AddScoped<ChatService>();

builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("Ai"));
AiOptions ai = builder.Configuration.GetSection("Ai").Get<AiOptions>() ?? new AiOptions();

if (ai.IsConfigured)
{
    builder.Services.AddChatClient(new OpenAI.Chat.ChatClient(
            ai.Model,
            new ApiKeyCredential(string.IsNullOrWhiteSpace(ai.ApiKey) ? "not-needed" : ai.ApiKey),
            new OpenAIClientOptions { Endpoint = ai.EndpointUri, NetworkTimeout = TimeSpan.FromMinutes(2) })
        .AsIChatClient());
    builder.Services.AddScoped<ListingDraftGenerator>();
    builder.Services.AddSingleton<AiConcurrency>();
}

builder.Services.AddHttpClient("demo-images", c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    // Wikimedia asks automated clients to identify themselves.
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MarketplaceDevSeeder/1.0 (development demo data)");
});
builder.Services.AddScoped<DevSeeder>();

var app = builder.Build();

// ---------- Maintenance commands (dotnet run -- help) ----------
if (Commands.IsCommand(args))
{
    return await Commands.RunAsync(app, args);
}

// ---------- Startup tasks ----------
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Seed:DevUsers"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DevSeeder>().SeedUsersAsync();
}

// ---------- Request pipeline (order matters) ----------
if (trustedProxyNetworks.Length > 0)
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

// Uploaded pictures. Served before authentication, so image requests never touch the database.
// The CSP header stops a file from ever running scripts, even if something slipped past validation.
var storage = (LocalFileStorage)app.Services.GetRequiredService<IFileStorage>();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(storage.RootPath),
    RequestPath = app.Configuration["Storage:PublicBasePath"] ?? "/files",
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        ctx.Context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
    },
});

app.UseAuthentication();
app.UseRateLimiter();                              // before the session check: rejected requests cost no database query
app.UseMiddleware<SessionValidationMiddleware>();
app.UseAuthorization();

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();                 // /openapi/v1.json, used by the React client generator (Orval)
    app.MapScalarApiReference();      // /scalar, interactive API docs
}

if (app.Environment.IsDevelopment())
{
    app.Lifetime.ApplicationStarted.Register(() => app.Logger.LogInformation(
        "API ready. Docs: {Url}/scalar   Web app (run 'npm run dev' in web/): http://localhost:5173",
        app.Urls.FirstOrDefault() ?? "http://localhost:5080"));
}

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapPasswordResetEndpoints();
app.MapCategoryEndpoints();
app.MapAdEndpoints();
app.MapUploadEndpoints();
app.MapProfileEndpoints();
app.MapChatEndpoints();
app.MapSavedEndpoints();
app.MapAdminEndpoints();
app.MapAiEndpoints();
app.MapRecommendationEndpoints();
app.MapHub<ChatHub>("/hubs/chat");

await app.RunAsync();
return 0;
