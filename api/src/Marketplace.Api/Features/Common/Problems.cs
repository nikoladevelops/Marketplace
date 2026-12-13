namespace Marketplace.Api.Features.Common;

// Error responses all use the RFC 9457 "problem details" JSON shape:
// { "status": 400, "title": "...", "detail": "...", "errors": { "field": ["message"] }, "code": "..." }.
// "code" is a stable machine-readable string the React app can switch on.
public static class Problems
{
    public static IResult Validation(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    public static IResult Validation(IDictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors);

    public static IResult Forbidden(string code, string detail) =>
        TypedResults.Problem(statusCode: 403, title: "Forbidden", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult Conflict(string code, string detail) =>
        TypedResults.Problem(statusCode: 409, title: "Conflict", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult TooManyRequests(string code, string detail) =>
        TypedResults.Problem(statusCode: 429, title: "Too Many Requests", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult NotFound(string detail) =>
        TypedResults.Problem(statusCode: 404, title: "Not Found", detail: detail);
}
