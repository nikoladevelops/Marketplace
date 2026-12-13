using System.Security.Claims;
using Marketplace.Api.Domain;

namespace Marketplace.Api.Infrastructure.Auth;

public static class ClaimsPrincipalExtensions
{
    // Only call this on endpoints that require authorization: there the id is always present.
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("The endpoint must require authorization.");

    public static string? FindUserId(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(Roles.Admin);
}
