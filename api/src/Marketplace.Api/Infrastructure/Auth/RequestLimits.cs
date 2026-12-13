namespace Marketplace.Api.Infrastructure.Auth;

// Maximum request body sizes. Kestrel refuses bigger bodies with 413 before the endpoint runs.
public static class RequestLimits
{
    public const long DefaultBytes = 1024 * 1024;

    // One image of at most 5 MB plus the multipart overhead. Slightly bigger files still reach
    // the endpoint, which answers with a clear "at most 5 MB" message.
    public const long OneImageBytes = 6 * 1024 * 1024;

    // Up to four images for the AI suggestion.
    public const long FourImagesBytes = 21 * 1024 * 1024;

    public static RouteHandlerBuilder WithRequestSizeLimit(this RouteHandlerBuilder endpoint, long bytes) =>
        endpoint.WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(bytes));
}
