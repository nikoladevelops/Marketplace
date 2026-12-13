using System.Security.Claims;
using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Infrastructure.Auth;

public enum SessionState { Valid, AccountDeleted, Banned, Expired }

// Cookies and bearer tokens are valid until they expire, even if the account changes meanwhile.
// So every authenticated request (and every chat hub call) checks the account with one small query:
//   - account deleted                      -> 401
//   - account banned                       -> 403 with code "account_banned"
//   - security stamp changed since sign-in -> 401 (password change, role change, ban/unban,
//                                             "log out everywhere" all rotate the stamp)
// A ban or role change therefore takes effect immediately instead of after token expiry.
public static class Sessions
{
    public static async Task<SessionState> CheckAsync(ClaimsPrincipal user, AppDbContext db, IdentityOptions identity, CancellationToken ct)
    {
        string? userId = user.FindUserId();

        var account = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Status, u.SecurityStamp })
            .FirstOrDefaultAsync(ct);

        if (account is null)
        {
            return SessionState.AccountDeleted;
        }

        if (account.Status == AccountStatus.Banned)
        {
            return SessionState.Banned;
        }

        string? stampInToken = user.FindFirstValue(identity.ClaimsIdentity.SecurityStampClaimType);

        return stampInToken == account.SecurityStamp ? SessionState.Valid : SessionState.Expired;
    }
}

public sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public const string BannedErrorCode = "account_banned";

    public async Task InvokeAsync(HttpContext context, AppDbContext db, IOptions<IdentityOptions> identityOptions)
    {
        if (context.User.FindUserId() is null)
        {
            await next(context);
            return;
        }

        switch (await Sessions.CheckAsync(context.User, db, identityOptions.Value, context.RequestAborted))
        {
            case SessionState.Valid:
                await next(context);
                break;
            case SessionState.Banned:
                await WriteProblemAsync(context, StatusCodes.Status403Forbidden, BannedErrorCode, "This account has been suspended.");
                break;
            case SessionState.AccountDeleted:
                await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", "This account no longer exists.");
                break;
            default:
                await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", "Your session has expired. Please sign in again.");
                break;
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
