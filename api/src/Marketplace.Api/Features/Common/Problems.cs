using Microsoft.AspNetCore.Http.HttpResults;

namespace Marketplace.Api.Features.Common;

// Error responses all use the RFC 9457 "problem details" JSON shape:
// { "status": 400, "title": "...", "detail": "...", "errors": { "field": ["message"] }, "code": "..." }.
// "code" is a stable machine-readable string the React app can switch on. The messages are written in
// English here and translated on the way out (see ErrorTranslations).
public static class Problems
{
    public static ProblemHttpResult Of(int status, string code, string detail) =>
        TypedResults.Problem(statusCode: status, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static ValidationProblem Validation(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    public static ValidationProblem Validation(IDictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors);

    public static ProblemHttpResult Forbidden(string code, string detail) => Of(403, code, detail);

    public static ProblemHttpResult Conflict(string code, string detail) => Of(409, code, detail);

    public static ProblemHttpResult TooManyRequests(string code, string detail) => Of(429, code, detail);

    public static ProblemHttpResult NotFound(string detail) => TypedResults.Problem(statusCode: 404, detail: detail);
}
