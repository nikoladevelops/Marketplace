using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Infrastructure.Auth;

// Cookies and bearer tokens are valid until they expire, even if the account changes meanwhile.
// This middleware checks the account on every authenticated request (one small query):
//   - account deleted                      -> 401
//   - account banned                       -> 403 with code "account_banned"
//   - security stamp changed since sign-in -> 401 (password change, role change, ban/unban,
//                                             "log out everywhere" all rotate the stamp)
// So a ban or role change takes effect immediately instead of after token expiry.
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

        if (account is null)
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", "This account no longer exists.");
            return;
        }

        if (account.Status == AccountStatus.Banned)
        {
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, BannedErrorCode, "This account has been suspended.");
            return;
        }

        string? stampInToken = context.User.FindFirst(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType)?.Value;

        if (stampInToken != account.SecurityStamp)
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "session_invalid", "Your session has expired. Please sign in again.");
            return;
        }

        await next(context);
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
