using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Infrastructure.Errors;

// Two requests changing the same thing at the same moment (a double click, a retry, a script): both
// pass the checks in the code, then the database's unique keys or row checks stop the second one.
// The same goes for a row that points to something deleted in that moment (a message for an ad
// that was just removed): the foreign key stops it.
// That is a conflict the client can recover from by reloading, not a server error, so it gets a 409
// instead of a 500. This covers every endpoint without a try/catch around each SaveChanges.
public sealed class ConflictExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public const string Message = "Someone changed this at the same moment. Please reload the page and try again.";

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        bool conflict = exception is DbUpdateConcurrencyException
            || (exception is DbUpdateException update && (AppDbContext.IsUniqueViolation(update) || AppDbContext.IsForeignKeyViolation(update)));

        if (!conflict)
        {
            return false;
        }

        http.Response.StatusCode = StatusCodes.Status409Conflict;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = { Status = StatusCodes.Status409Conflict, Detail = Message, Extensions = { ["code"] = "conflict" } },
        });
    }
}
