using System.Security.Claims;
using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Infrastructure.Auth;

// Cookies and bearer tokens are valid until they expire, even if the account changes meanwhile.
// So every authenticated request (including the request that opens a chat connection) checks the
// account with one small query:
//   - account banned                       -> 403 with code "account_banned"
//   - account deleted, or security stamp   -> the session is over: the request goes on as a visitor's,
//     changed since sign-in                   so public pages keep working and the sign-in form can be
//                                             used; endpoints that need an account answer 401 (password
//                                             change, role change, ban/unban and "log out everywhere"
//                                             all rotate the stamp)
// A ban or role change therefore takes effect immediately instead of after token expiry.
// Already open chat connections are closed by UserSessions.
//
// The answer is cached for a short time, so a busy user costs one query per 30 seconds instead of
// one per request. Everything that ends sessions goes through UserSessions, which drops the cached
// answer at once. (The cache is per API instance, like the chat connections.)
public sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public const string BannedErrorCode = "account_banned";

    // Endpoint metadata for the few endpoints that must work with an ended session: a suspended or
    // deleted user must still be able to sign out, or the cookie stays in the browser for two weeks.
    public sealed class Skip;

    private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(30);

    private sealed record Account(AccountStatus Status, string? SecurityStamp);

    public static string CacheKey(string userId) => $"session:{userId}";

    public async Task InvokeAsync(HttpContext context, AppDbContext db, IMemoryCache cache, IOptions<IdentityOptions> identityOptions)
    {
        string? userId = context.User.FindUserId();

        if (userId is null || context.GetEndpoint()?.Metadata.GetMetadata<Skip>() is not null)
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

        if (account?.Status == AccountStatus.Banned)
        {
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, BannedErrorCode, "This account has been suspended.");
        }
        else if (account is null || stampInToken != account.SecurityStamp)
        {
            await EndSessionAsync(context, account is null ? "This account no longer exists." : "Your session has expired. Please sign in again.");
        }
        else
        {
            await next(context);
        }
    }

    // The request goes on as a visitor's where no account is needed. Without this, a browser kept
    // sending its dead cookie and got 401 for everything, the ad list and the sign-in form included,
    // until the cookie expired two weeks later. The cookie itself is not deleted here: a request that
    // was already on its way with the old cookie (sent just before a password change) would then
    // delete the renewed cookie that arrived in the meantime. Signing in again replaces it anyway.
    private async Task EndSessionAsync(HttpContext context, string detail)
    {
        if (NeedsAccount(context.GetEndpoint()))
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", detail);
            return;
        }

        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        await next(context);
    }

    private static bool NeedsAccount(Endpoint? endpoint) =>
        endpoint?.Metadata.GetMetadata<IAuthorizeData>() is not null && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null;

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
