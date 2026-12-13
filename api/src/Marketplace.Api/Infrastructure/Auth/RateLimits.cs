using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

namespace Marketplace.Api.Infrastructure.Auth;

public sealed class RateLimitOptions
{
    // Tests raise these so they never trip by accident.
    public int AuthPerMinute { get; set; } = 10;
    public int RegistrationsPerHour { get; set; } = 10;
    public int UploadsPerMinute { get; set; } = 30;
    public int AiPerMinute { get; set; } = 5;
    public int MessagesPerMinute { get; set; } = 30;
    public int ChatActionsPerMinute { get; set; } = 120;
    public int SearchesPerMinute { get; set; } = 60;
    public int ContactRevealsPerHour { get; set; } = 30;
    public int AdsPerHour { get; set; } = 10;
}

// Named policies that endpoints opt into with .RequireRateLimiting(...).
// Signed-in users are counted per account, visitors per IP address (see ClientKey).
public static class RateLimits
{
    public const string Auth = "auth";
    public const string Registrations = "registrations";
    public const string Uploads = "uploads";
    public const string Ai = "ai";
    public const string Messages = "messages";
    public const string ChatActions = "chat-actions";
    public const string Searches = "searches";
    public const string ContactReveals = "contact-reveals";
    public const string AdCreation = "ad-creation";

    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var limits = config.GetSection("RateLimits").Get<RateLimitOptions>() ?? new RateLimitOptions();
        var minute = TimeSpan.FromMinutes(1);
        var hour = TimeSpan.FromHours(1);

        return services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            limiter.AddPolicy(Auth, http => Limit(http, limits.AuthPerMinute, minute));
            limiter.AddPolicy(Registrations, http => Limit(http, limits.RegistrationsPerHour, hour));
            limiter.AddPolicy(Uploads, http => Limit(http, limits.UploadsPerMinute, minute));
            limiter.AddPolicy(Ai, http => Limit(http, limits.AiPerMinute, minute));
            limiter.AddPolicy(Messages, http => Limit(http, limits.MessagesPerMinute, minute));
            limiter.AddPolicy(ChatActions, http => Limit(http, limits.ChatActionsPerMinute, minute));
            limiter.AddPolicy(Searches, http => Limit(http, limits.SearchesPerMinute, minute));
            limiter.AddPolicy(ContactReveals, http => Limit(http, limits.ContactRevealsPerHour, hour));
            limiter.AddPolicy(AdCreation, http => Limit(http, limits.AdsPerHour, hour));
        });
    }

    // A visitor is identified by their IPv4 address, or by the /64 block of an IPv6 address:
    // one home or phone connection usually owns a whole /64 (billions of addresses), so counting
    // single IPv6 addresses would let one client dodge every limit.
    public static string ClientKey(IPAddress? ip)
    {
        if (ip is null)
        {
            return "ip:unknown";
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (ip.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return $"ip:{ip}";
        }

        byte[] bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"ip:{new IPAddress(bytes)}/64";
    }

    // A sliding window (6 steps of 10 seconds for a minute) instead of a fixed one: with a fixed
    // window a client can send the full limit at 0:59 and again at 1:00.
    private static RateLimitPartition<string> Limit(HttpContext http, int permits, TimeSpan window) =>
        RateLimitPartition.GetSlidingWindowLimiter(
            http.User.FindUserId() is { } userId ? $"user:{userId}" : ClientKey(http.Connection.RemoteIpAddress),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = window,
                SegmentsPerWindow = 6,
                QueueLimit = 0,
            });
}
