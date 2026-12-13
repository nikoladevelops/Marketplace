using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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
public sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public const string BannedErrorCode = "account_banned";

    public async Task InvokeAsync(HttpContext context, AppDbContext db, IOptions<IdentityOptions> identityOptions)
    {
        string? userId = context.User.FindUserId();

        if (userId is null)
        {
            await next(context);
            return;
        }

        var account = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Status, u.SecurityStamp })
            .FirstOrDefaultAsync(context.RequestAborted);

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
