using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Infrastructure.Auth;

// Cookies and bearer tokens are valid until they expire, even if the account changes meanwhile.
// So every authenticated request (including the request that opens a chat connection) checks the
// account with one small query:
//   - account deleted                      -> 401
//   - account banned                       -> 403 with code "account_banned"
//   - security stamp changed since sign-in -> 401 (password change, role change, ban/unban,
//                                             "log out everywhere" all rotate the stamp)
// A ban or role change therefore takes effect immediately instead of after token expiry.
// Already open chat connections are closed by UserSessions.
//
// The answer is cached for a short time, so a busy user costs one query per 30 seconds instead of
// one per request. Everything that ends sessions goes through UserSessions, which drops the cached
// answer at once. (The cache is per API instance, like the chat connections.)
public sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public const string BannedErrorCode = "account_banned";

    private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(30);

    private sealed record Account(AccountStatus Status, string? SecurityStamp);

    public static string CacheKey(string userId) => $"session:{userId}";

    public async Task InvokeAsync(HttpContext context, AppDbContext db, IMemoryCache cache, IOptions<IdentityOptions> identityOptions)
    {
        string? userId = context.User.FindUserId();

        if (userId is null)
        {
            await next(context);
            return;
        }

        Account? account = await cache.GetOrCreateAsync(CacheKey(userId), entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheTime;
            return db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new Account(u.Status, u.SecurityStamp))
                .FirstOrDefaultAsync(context.RequestAborted);
        });

        string? stampInToken = context.User.FindFirst(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType)?.Value;

        if (account is null)
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", "This account no longer exists.");
        }
        else if (account.Status == AccountStatus.Banned)
        {
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, BannedErrorCode, "This account has been suspended.");
        }
        else if (stampInToken != account.SecurityStamp)
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", "Your session has expired. Please sign in again.");
        }
        else
        {
            await next(context);
        }
    }

    private static async Task WriteProblemAsync(HttpContext context, int status, string code, string detail)
    {
        var problems = context.RequestServices.GetRequiredService<IProblemDetailsService>();
        context.Response.StatusCode = status;

        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails =
            {
                Status = status,
                Title = status == 403 ? "Forbidden" : "Unauthorized",
                Detail = detail,
                Extensions = { ["code"] = code },
            },
        });
    }
}
