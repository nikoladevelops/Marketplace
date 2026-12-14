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
    [property: Required, StringLength(AppUser.UserNameMax, MinimumLength = AppUser.UserNameMin), RegularExpression(AppUser.UserNamePattern, ErrorMessage = "Use letters and digits, with '_', '-' or '.' only between them.")] string UserName,
    [property: Required, StringLength(100)] string Email,
    [property: Required, StringLength(100, MinimumLength = 8)] string Password,
    ProofOfWork? Proof);

// "Login" accepts the user name or the email address.
public sealed record LoginRequest(
    [property: Required, StringLength(100)] string Login,
    [property: Required, StringLength(100)] string Password,
    bool RememberMe = false,
    ProofOfWork? Proof = null);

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
    // After this many wrong passwords in a row, a login needs a solved challenge (see Challenges).
    public const int FailedLoginsBeforeChallenge = 3;

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapGet("/challenge", (Challenges challenges) => TypedResults.Ok(challenges.Create())).WithName("GetChallenge");
        group.MapPost("/register", RegisterAsync).WithName("Register")
            .Produces<CurrentUserResponse>(201).ProducesValidationProblem().ProducesProblem(428).RequireRateLimiting(RateLimits.Registrations);
        group.MapPost("/login", LoginAsync).WithName("Login")
            .Produces<AccessTokenResponse>().ProducesProblem(401).ProducesProblem(403).ProducesProblem(428).ProducesProblem(429).RequireRateLimiting(RateLimits.Auth);
        group.MapPost("/refresh", RefreshAsync).WithName("RefreshToken").Produces<AccessTokenResponse>().Produces(401).RequireRateLimiting(RateLimits.Auth);
        group.MapPost("/logout", LogoutAsync).WithName("Logout").WithMetadata(new SessionValidationMiddleware.Skip());
        group.MapPost("/logout-everywhere", LogoutEverywhereAsync).WithName("LogoutEverywhere").RequireAuthorization();
        group.MapGet("/me", GetMeAsync).WithName("GetCurrentUser").RequireAuthorization();
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request, Challenges challenges, UserManager<AppUser> users, AppDbContext db, IFileStorage storage)
    {
        string userName = request.UserName.Trim(), email = request.Email.Trim();

        if (!TextRules.IsEmail(email))
        {
            return Problems.Validation("email", "Enter a valid email address.");
        }

        if (IsReservedUserName(userName))
        {
            return Problems.Validation("userName", "This user name is reserved. Please choose another one.");
        }

        // Every registration costs the client about a second of work: cheap for a person, expensive for a bot.
        // Checked after the cheap checks above, so a typo does not waste the solved challenge.
        if (!challenges.TryUse(request.Proof))
        {
            return ChallengeRequired();
        }

        var user = new AppUser { UserName = userName, Email = email };

        IdentityResult result = await users.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            return TypedResults.ValidationProblem(ToErrors(result));
        }

        await users.AddToRoleAsync(user, Roles.Seller);

        CurrentUserResponse me = await BuildCurrentUserAsync(user.Id, db, users, storage);

        return TypedResults.Created("/api/auth/me", me);
    }

    // Names that would pass for the site's staff in a chat: "admin_7", "Support", "the.moderator", "sysadmin".
    // Separators and digits are ignored, so "ad-min" counts too. Only a name that starts or ends with such a
    // word is refused: "badminton" or "transporter" are ordinary names, though they contain "admin" and "support".
    // Existing accounts (the seeded "admin") are not affected.
    private static readonly string[] ReservedWords = ["admin", "moderator", "support", "marketplace", "official"];

    internal static bool IsReservedUserName(string userName)
    {
        string letters = new string(userName.Where(char.IsLetter).ToArray()).ToLowerInvariant();
        return ReservedWords.Any(word => letters.StartsWith(word, StringComparison.Ordinal) || letters.EndsWith(word, StringComparison.Ordinal));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request, bool? useCookies, Challenges challenges, SignInManager<AppUser> signIn, UserManager<AppUser> users,
        AppDbContext db, UnknownLoginFailures unknownLogins)
    {
        string login = TextRules.Clean(request.Login);
        AppUser? user = login.Contains('@') ? await users.FindByEmailAsync(login) : await users.FindByNameAsync(login);

        // An unknown login gets the same answers as a real one, so nobody can probe which emails are
        // registered: "wrong user name or password", the security check after a few attempts (counted
        // in memory, as there is no account to count on), and a password hash that takes as long as a real check.
        if (user is null)
        {
            if (unknownLogins.Count(login) >= FailedLoginsBeforeChallenge && !challenges.TryUse(request.Proof))
            {
                return ChallengeRequired();
            }

            users.PasswordHasher.HashPassword(new AppUser(), request.Password);
            unknownLogins.Add(login);

            return InvalidLogin();
        }

        // Brute-force protection without a lockout: user names are public, so a lockout would let anyone
        // lock every seller out. After a few wrong passwords, guessing needs a solved challenge per attempt.
        // The check runs before the password check, so it reveals nothing about the password.
        if (user.AccessFailedCount >= FailedLoginsBeforeChallenge && !challenges.TryUse(request.Proof))
        {
            return ChallengeRequired();
        }

        signIn.AuthenticationScheme = useCookies == true ? IdentityConstants.ApplicationScheme : IdentityConstants.BearerScheme;

        // A successful sign-in resets AccessFailedCount (Identity does that).
        SignInResult result = await signIn.PasswordSignInAsync(user, request.Password, isPersistent: request.RememberMe, lockoutOnFailure: false);

        if (result.Succeeded)
        {
            // The sign-in already wrote the cookie or the token JSON to the response.
            return TypedResults.Empty;
        }

        if (result.IsNotAllowed)
        {
            // AppSignInManager.CanSignInAsync said no: the account is banned.
            return Problems.Forbidden(SessionValidationMiddleware.BannedErrorCode, "This account has been suspended.");
        }

        // One UPDATE, so parallel wrong guesses cannot overwrite each other's count.
        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1));

        return InvalidLogin();
    }

    private static IResult ChallengeRequired() =>
        Problems.Of(428, "challenge_required", "Please complete the security check and try again.");

    private static IResult InvalidLogin() =>
        Problems.Of(401, "invalid_credentials", "Wrong user name or password.");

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

    // Invalidates every cookie and token issued so far and closes open chat connections.
    private static async Task<NoContent> LogoutEverywhereAsync(HttpContext http, UserManager<AppUser> users, UserSessions sessions)
    {
        AppUser? user = await users.FindByIdAsync(http.User.GetUserId());

        if (user is not null)
        {
            await sessions.EndAllAsync(user);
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
