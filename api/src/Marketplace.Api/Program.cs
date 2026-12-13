using System.ClientModel;
using System.Text.Json.Serialization;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Admin;
using Marketplace.Api.Features.Ads;
using Marketplace.Api.Features.Ai;
using Marketplace.Api.Features.Auth;
using Marketplace.Api.Features.Categories;
using Marketplace.Api.Features.Chat;
using Marketplace.Api.Features.Profiles;
using Marketplace.Api.Features.Recommendations;
using Marketplace.Api.Features.Uploads;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Cli;
using Marketplace.Api.Infrastructure.Database;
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
using OpenAI;
using Scalar.AspNetCore;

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
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

// Keys that sign cookies and tokens are stored in Postgres, so sessions survive restarts and
// several API instances can share them.
builder.Services.AddDataProtection().PersistKeysToDbContext<AppDbContext>().SetApplicationName("Marketplace");

// ---------- HTTP basics ----------
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()); // enums travel as "Pending", not 0
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;      // numbers are numbers, never "12"
});
builder.Services.AddOpenApi();
builder.Services.AddAppRateLimiting(builder.Configuration);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Behind a reverse proxy (Caddy, nginx) the real client IP and scheme come from these headers.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

// ---------- Identity: accounts, cookies, bearer tokens ----------
builder.Services
    .AddIdentityApiEndpoints<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_.-";
        o.Password.RequiredLength = 8;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddSignInManager<AppSignInManager>()
    .AddEntityFrameworkStores<AppDbContext>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "marketplace_session";
    o.Cookie.HttpOnly = true;                       // JavaScript cannot read it (XSS cannot steal it)
    o.Cookie.SameSite = SameSiteMode.Lax;           // other sites cannot send it with POST/PUT/DELETE (CSRF)
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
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
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();
builder.Services.AddSingleton<OrphanImageCleanup>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<OrphanImageCleanup>());

builder.Services.AddSignalR(o =>
{
    o.AddFilter<BannedUserHubFilter>();
    o.MaximumReceiveMessageSize = 32 * 1024;
});
builder.Services.AddScoped<ChatService>();

builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("Ai"));
AiOptions ai = builder.Configuration.GetSection("Ai").Get<AiOptions>() ?? new AiOptions();

if (ai.IsConfigured)
{
    builder.Services.AddChatClient(new OpenAI.Chat.ChatClient(
            ai.Model,
            new ApiKeyCredential(string.IsNullOrWhiteSpace(ai.ApiKey) ? "not-needed" : ai.ApiKey),
            new OpenAIClientOptions { Endpoint = new Uri(ai.Endpoint!), NetworkTimeout = TimeSpan.FromMinutes(2) })
        .AsIChatClient());
    builder.Services.AddScoped<ListingDraftGenerator>();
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
app.UseForwardedHeaders();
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
app.UseMiddleware<SessionValidationMiddleware>();
app.UseRateLimiter();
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
app.MapCategoryEndpoints();
app.MapAdEndpoints();
app.MapUploadEndpoints();
app.MapProfileEndpoints();
app.MapChatEndpoints();
app.MapAdminEndpoints();
app.MapAiEndpoints();
app.MapRecommendationEndpoints();
app.MapHub<ChatHub>("/hubs/chat");

await app.RunAsync();
return 0;
