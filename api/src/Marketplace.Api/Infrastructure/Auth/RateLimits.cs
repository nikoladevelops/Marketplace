using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Marketplace.Api.Infrastructure.Auth;

public sealed class RateLimitOptions
{
    // Requests per minute. Tests raise these so they never trip by accident.
    public int AuthPerMinute { get; set; } = 10;
    public int UploadsPerMinute { get; set; } = 30;
    public int AiPerMinute { get; set; } = 5;
    public int MessagesPerMinute { get; set; } = 30;
}

// Named policies that endpoints opt into with .RequireRateLimiting(...).
// Anonymous endpoints are limited per IP address, signed-in ones per user.
public static class RateLimits
{
    public const string Auth = "auth";
    public const string Uploads = "uploads";
    public const string Ai = "ai";
    public const string Messages = "messages";

    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var options = config.GetSection("RateLimits").Get<RateLimitOptions>() ?? new RateLimitOptions();

        return services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            limiter.AddPolicy(Auth, http => PerMinute(PartitionKey(http), options.AuthPerMinute));
            limiter.AddPolicy(Uploads, http => PerMinute(PartitionKey(http), options.UploadsPerMinute));
            limiter.AddPolicy(Ai, http => PerMinute(PartitionKey(http), options.AiPerMinute));
            limiter.AddPolicy(Messages, http => PerMinute(PartitionKey(http), options.MessagesPerMinute));
        });
    }

    private static string PartitionKey(HttpContext http) =>
        http.User.FindUserId() is { } userId
            ? $"user:{userId}"
            : $"ip:{http.Connection.RemoteIpAddress}";

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });
}
