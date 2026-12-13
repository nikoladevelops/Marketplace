using System.ComponentModel.DataAnnotations;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Features.Auth;

public sealed record RegisterRequest(
    [property: Required, StringLength(15, MinimumLength = 3), RegularExpression("^[a-zA-Z0-9_.-]+$", ErrorMessage = "Use letters, digits, '_', '-' or '.'.")] string UserName,
    [property: Required, EmailAddress, StringLength(100)] string Email,
    [property: Required, StringLength(100, MinimumLength = 8)] string Password);

// "Login" accepts the user name or the email address.
public sealed record LoginRequest(
    [property: Required, StringLength(100)] string Login,
    [property: Required, StringLength(100)] string Password,
    bool RememberMe = false);

public sealed record RefreshRequest([property: Required] string RefreshToken);

public sealed record CurrentUserResponse(
    string Id,
    string UserName,
    string Email,
    string? AvatarUrl,
    IReadOnlyList<string> Roles,
    int AdCount,
    int MaxAds);

// Two ways to stay signed in, chosen per login:
//   POST /api/auth/login?useCookies=true  -> HttpOnly cookie (the React web app; JavaScript cannot read it)
//   POST /api/auth/login                  -> JSON with accessToken + refreshToken (the mobile app)
// The cookie/bearer handling itself comes from ASP.NET Core Identity (AddIdentityApiEndpoints);
// these endpoints add user names, roles, ban handling and lockout.
public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/register", RegisterAsync).WithName("Register").RequireRateLimiting(RateLimits.Auth);
        group.MapPost("/login", LoginAsync).WithName("Login").Produces<AccessTokenResponse>().ProducesProblem(401).ProducesProblem(403).ProducesProblem(429).RequireRateLimiting(RateLimits.Auth);
        group.MapPost("/refresh", RefreshAsync).WithName("RefreshToken").Produces<AccessTokenResponse>().Produces(401).RequireRateLimiting(RateLimits.Auth);
        group.MapPost("/logout", LogoutAsync).WithName("Logout");
        group.MapPost("/logout-everywhere", LogoutEverywhereAsync).WithName("LogoutEverywhere").RequireAuthorization();
        group.MapGet("/me", GetMeAsync).WithName("GetCurrentUser").RequireAuthorization();
    }

    private static async Task<Results<Created<CurrentUserResponse>, ValidationProblem>> RegisterAsync(
        RegisterRequest request, UserManager<AppUser> users, AppDbContext db, IFileStorage storage)
    {
        var user = new AppUser { UserName = request.UserName.Trim(), Email = request.Email.Trim() };

        IdentityResult result = await users.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            return TypedResults.ValidationProblem(ToErrors(result));
        }

        await users.AddToRoleAsync(user, Roles.Seller);

        CurrentUserResponse me = await BuildCurrentUserAsync(user.Id, db, users, storage);

        return TypedResults.Created("/api/auth/me", me);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request, bool? useCookies, SignInManager<AppUser> signIn, UserManager<AppUser> users)
    {
        string login = request.Login.Trim();
        AppUser? user = login.Contains('@') ? await users.FindByEmailAsync(login) : await users.FindByNameAsync(login);

        // Same message for "no such user" and "wrong password", so nobody can probe which accounts exist.
        if (user is null)
        {
            return InvalidLogin();
        }

        signIn.AuthenticationScheme = useCookies == true ? IdentityConstants.ApplicationScheme : IdentityConstants.BearerScheme;

        // lockoutOnFailure: after 5 wrong passwords the account is locked for 5 minutes (brute-force protection).
        SignInResult result = await signIn.PasswordSignInAsync(user, request.Password, isPersistent: request.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            // The sign-in already wrote the cookie or the token JSON to the response.
            return TypedResults.Empty;
        }

        if (result.IsLockedOut)
        {
            return TypedResults.Problem(statusCode: 429, title: "Too Many Requests", detail: "Too many failed attempts. Try again in a few minutes.",
                extensions: new Dictionary<string, object?> { ["code"] = "locked_out" });
        }

        if (result.IsNotAllowed)
        {
            // AppSignInManager.CanSignInAsync said no: the account is banned.
            return Problems.Forbidden(SessionValidationMiddleware.BannedErrorCode, "This account has been suspended.");
        }

        return InvalidLogin();
    }

    private static IResult InvalidLogin() =>
        TypedResults.Problem(statusCode: 401, title: "Unauthorized", detail: "Wrong user name or password.",
            extensions: new Dictionary<string, object?> { ["code"] = "invalid_credentials" });

    // Same logic as Identity's built-in /refresh: the refresh token is only accepted while the
    // user's security stamp is unchanged, so a ban or password change also kills refresh tokens.
    private static async Task<IResult> RefreshAsync(
        RefreshRequest request, SignInManager<AppUser> signIn, IOptionsMonitor<BearerTokenOptions> bearerOptions, TimeProvider time)
    {
        var protector = bearerOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector;
        AuthenticationTicket? ticket = protector.Unprotect(request.RefreshToken);

        if (ticket?.Properties.ExpiresUtc is not { } expires || time.GetUtcNow() >= expires
            || await signIn.ValidateSecurityStampAsync(ticket.Principal) is not { } user
            || user.Status == AccountStatus.Banned)
        {
            return TypedResults.Challenge();
        }

        var principal = await signIn.CreateUserPrincipalAsync(user);

        return TypedResults.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
    }

    // Clears the cookie. Bearer clients simply forget their tokens.
    private static async Task<NoContent> LogoutAsync(HttpContext http, CancellationToken ct)
    {
        await http.SignOutAsync(IdentityConstants.ApplicationScheme);

        return TypedResults.NoContent();
    }

    // Rotating the security stamp invalidates every cookie and token issued so far.
    private static async Task<NoContent> LogoutEverywhereAsync(HttpContext http, UserManager<AppUser> users)
    {
        AppUser? user = await users.FindByIdAsync(http.User.GetUserId());

        if (user is not null)
        {
            await users.UpdateSecurityStampAsync(user);
        }

        await http.SignOutAsync(IdentityConstants.ApplicationScheme);

        return TypedResults.NoContent();
    }

    private static async Task<Ok<CurrentUserResponse>> GetMeAsync(HttpContext http, AppDbContext db, UserManager<AppUser> users, IFileStorage storage) =>
        TypedResults.Ok(await BuildCurrentUserAsync(http.User.GetUserId(), db, users, storage));

    internal static async Task<CurrentUserResponse> BuildCurrentUserAsync(string userId, AppDbContext db, UserManager<AppUser> users, IFileStorage storage)
    {
        AppUser user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);
        IList<string> roles = await users.GetRolesAsync(user);
        int adCount = await db.Ads.CountAsync(a => a.OwnerId == userId);

        return new CurrentUserResponse(
            user.Id,
            user.UserName!,
            user.Email!,
            user.AvatarKey is null ? null : storage.GetUrl(user.AvatarKey),
            roles.Order().ToList(),
            adCount,
            MaxAdsFor(roles));
    }

    public static int MaxAdsFor(ICollection<string> roles) =>
        roles.Contains(Roles.Premium) || roles.Contains(Roles.Admin) ? Roles.PremiumMaxAds : Roles.SellerMaxAds;

    public static int MaxAdsFor(System.Security.Claims.ClaimsPrincipal user) =>
        user.IsInRole(Roles.Premium) || user.IsInRole(Roles.Admin) ? Roles.PremiumMaxAds : Roles.SellerMaxAds;

    // Identity error codes look like "DuplicateUserName" or "PasswordTooShort"; map them to fields.
    private static Dictionary<string, string[]> ToErrors(IdentityResult result) =>
        result.Errors
            .GroupBy(e => e.Code switch
            {
                var c when c.Contains("UserName", StringComparison.Ordinal) => "userName",
                var c when c.Contains("Email", StringComparison.Ordinal) => "email",
                var c when c.StartsWith("Password", StringComparison.Ordinal) => "password",
                _ => "general",
            })
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
}
