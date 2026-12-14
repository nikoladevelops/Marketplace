using Microsoft.AspNetCore.Diagnostics;

namespace Marketplace.Api.Infrastructure.Errors;

// A body that is not JSON, a word where a number belongs, a missing body: ASP.NET Core throws
// BadHttpRequestException before our code runs. That is the client's mistake, so it gets a 400 with a
// plain message and a code, and only a debug log line (as an error with a stack trace, anyone could
// flood the logs by sending garbage). Its own message names our C# types, so it is not sent back.
public sealed class BadRequestExceptionHandler(IProblemDetailsService problemDetails, ILogger<BadRequestExceptionHandler> logger) : IExceptionHandler
{
    public const string Message = "The request could not be read. Check the values and try again.";

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        if (exception is not BadHttpRequestException bad)
        {
            return false;
        }

        logger.LogDebug(exception, "Unreadable request to {Path}", http.Request.Path);
        http.Response.StatusCode = bad.StatusCode;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = { Status = bad.StatusCode, Detail = Message, Extensions = { ["code"] = "bad_request" } },
        });
    }
}
