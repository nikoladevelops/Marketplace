using System.ComponentModel.DataAnnotations;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Ads;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Profiles;

public sealed record PublicProfileResponse(
    string UserName,
    string? Description,
    string? AvatarUrl,
    DateTime MemberSinceUtc,
    ContactInfo? Phone,
    ContactInfo? Email,
    bool IsBanned,
    bool IsAdmin,
    bool IsBlockedByMe);

public sealed record ContactDetailsResponse(string? Phone, string? Email);

// The signed-in user's own editable profile.
public sealed record MyProfileResponse(
    string UserName,
    string Email,
    string? Description,
    string? AvatarUrl,
    string? PhoneNumber,
    bool ShowPhone,
    bool ShowEmail);

public sealed record UpdateProfileRequest(
    [property: StringLength(250)] string? Description,
    [property: StringLength(15)] string? PhoneNumber,
    bool ShowPhone,
    bool ShowEmail);

public sealed record ChangePasswordRequest(
    [property: Required, StringLength(100)] string CurrentPassword,
    [property: Required, StringLength(100, MinimumLength = 8)] string NewPassword);

public static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users").WithTags("Profiles");
        users.MapGet("/{userName}", GetPublicAsync).WithName("GetPublicProfile");
        users.MapGet("/{userName}/ads", GetUserAdsAsync).WithName("GetUserAds");
        users.MapGet("/{userName}/contact", RevealContactAsync).WithName("RevealContact")
            .Produces<ContactDetailsResponse>().ProducesProblem(403).ProducesProblem(404).ProducesProblem(429)
            .RequireAuthorization().RequireRateLimiting(RateLimits.ContactReveals);

        var me = app.MapGroup("/api/me").WithTags("Profiles").RequireAuthorization();
        me.MapGet("/profile", GetMineAsync).WithName("GetMyProfile");
        me.MapPut("/profile", UpdateMineAsync).WithName("UpdateMyProfile");
        me.MapPut("/avatar", UploadAvatarAsync).WithName("UploadAvatar")
            .RequireRateLimiting(RateLimits.Uploads).WithRequestSizeLimit(RequestLimits.OneImageBytes).DisableAntiforgery();
        me.MapDelete("/avatar", DeleteAvatarAsync).WithName("DeleteAvatar");
        me.MapPost("/password", ChangePasswordAsync).WithName("ChangePassword").RequireRateLimiting(RateLimits.Auth);
    }

    private static async Task<Results<Ok<PublicProfileResponse>, ProblemHttpResult>> GetPublicAsync(
        string userName, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string? viewerId = http.User.FindUserId();
        bool viewerIsAdmin = http.User.IsAdmin();

        var user = await db.Users.AsNoTracking()
            .Where(u => u.NormalizedUserName == userName.ToUpperInvariant())
            .Select(u => new
            {
                u.Id, u.UserName, u.Description, u.AvatarKey, u.CreatedAtUtc, u.PhoneNumber, u.ShowPhone, u.Email, u.ShowEmail, u.Status,
                IsAdmin = db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Admin)),
                IsBlockedByMe = viewerId != null && db.UserBlocks.Any(b => b.BlockerId == viewerId && b.BlockedId == u.Id),
            })
            .FirstOrDefaultAsync(ct);

        if (user is null)
        {
            return TypedResults.Problem(statusCode: 404, title: "Not Found", detail: "No such user.");
        }

        bool fullContact = viewerId == user.Id || viewerIsAdmin;

        return TypedResults.Ok(new PublicProfileResponse(
            user.UserName!,
            user.Description,
            user.AvatarKey is null ? null : storage.GetUrl(user.AvatarKey),
            user.CreatedAtUtc,
            ContactVisibility.Resolve(user.PhoneNumber, user.ShowPhone, fullContact, ContactVisibility.CensorPhone),
            ContactVisibility.Resolve(user.Email, user.ShowEmail, fullContact, ContactVisibility.CensorEmail),
            user.Status == AccountStatus.Banned,
            user.IsAdmin,
            user.IsBlockedByMe));
    }

    // The "Show phone number" button. Rate limited per user, so one account cannot collect
    // the contact details of every seller.
    private static async Task<IResult> RevealContactAsync(string userName, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        string viewerId = http.User.GetUserId();
        bool viewerIsAdmin = http.User.IsAdmin();

        var user = await db.Users.AsNoTracking()
            .Where(u => u.NormalizedUserName == userName.ToUpperInvariant())
            .Select(u => new
            {
                u.Id, u.PhoneNumber, u.ShowPhone, u.Email, u.ShowEmail, u.Status,
                HasBlockedViewer = db.UserBlocks.Any(b => b.BlockerId == u.Id && b.BlockedId == viewerId),
            })
            .FirstOrDefaultAsync(ct);

        if (user is null || (user.Status == AccountStatus.Banned && !viewerIsAdmin))
        {
            return Problems.NotFound("No such user.");
        }

        if (user.HasBlockedViewer && !viewerIsAdmin)
        {
            return Problems.Forbidden("blocked", "This user does not share contact details with you.");
        }

        bool everything = viewerIsAdmin || user.Id == viewerId;

        return TypedResults.Ok(new ContactDetailsResponse(
            everything || user.ShowPhone ? user.PhoneNumber : null,
            everything || user.ShowEmail ? user.Email : null));
    }

    private static async Task<Ok<PagedResult<AdSummary>>> GetUserAdsAsync(
        string userName, int? page, int? pageSize, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize, 12, 48);

        var ads = db.Ads.AsNoTracking()
            .VisibleTo(http.User.FindUserId(), http.User.IsAdmin())
            .Where(a => a.Owner.NormalizedUserName == userName.ToUpperInvariant())
            .OrderByDescending(a => a.CreatedAtUtc).ThenByDescending(a => a.Id);

        int total = await ads.CountAsync(ct);
        var items = await ads.Skip((p - 1) * size).Take(size).ToSummariesAsync(storage, ct);

        return TypedResults.Ok(new PagedResult<AdSummary>(items, p, size, total));
    }

    private static async Task<Ok<MyProfileResponse>> GetMineAsync(HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        AppUser user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == http.User.GetUserId(), ct);

        return TypedResults.Ok(ToMyProfile(user, storage));
    }

    private static async Task<Results<Ok<MyProfileResponse>, ValidationProblem>> UpdateMineAsync(
        UpdateProfileRequest request, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string? phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        if (request.ShowPhone && phone is null)
        {
            return Problems.Validation("phoneNumber", "Add a phone number to show it.");
        }

        if (phone is not null && !PhoneNumbers.IsValid(phone))
        {
            return Problems.Validation("phoneNumber", "Use 8 to 15 digits, without spaces or symbols.");
        }

        string description = TextRules.Clean(request.Description);

        if (TextRules.ContainsLink(description))
        {
            return Problems.Validation("description", "Links are not allowed in profiles.");
        }

        AppUser user = await db.Users.FirstAsync(u => u.Id == http.User.GetUserId(), ct);
        user.Description = description.Length == 0 ? null : description;
        user.PhoneNumber = phone;
        user.ShowPhone = request.ShowPhone;
        user.ShowEmail = request.ShowEmail;
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToMyProfile(user, storage));
    }

    private static async Task<Results<Ok<MyProfileResponse>, ValidationProblem>> UploadAvatarAsync(
        IFormFile file, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var (jpeg, error) = await ImageProcessor.ReadAsync(file, ImageProcessor.AvatarSide, ct);

        if (jpeg is null)
        {
            return Problems.Validation("file", error!);
        }

        AppUser user = await db.Users.FirstAsync(u => u.Id == http.User.GetUserId(), ct);
        string? oldKey = user.AvatarKey;

        user.AvatarKey = await storage.SaveAsync(new MemoryStream(jpeg), "avatars", ImageProcessor.Extension, ct);
        await db.SaveChangesAsync(ct);

        if (oldKey is not null)
        {
            await storage.DeleteAsync(oldKey, ct);
        }

        return TypedResults.Ok(ToMyProfile(user, storage));
    }

    private static async Task<Ok<MyProfileResponse>> DeleteAvatarAsync(HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        AppUser user = await db.Users.FirstAsync(u => u.Id == http.User.GetUserId(), ct);
        string? oldKey = user.AvatarKey;
        user.AvatarKey = null;
        await db.SaveChangesAsync(ct);

        if (oldKey is not null)
        {
            await storage.DeleteAsync(oldKey, ct);
        }

        return TypedResults.Ok(ToMyProfile(user, storage));
    }

    // Changing the password rotates the security stamp, which signs out every other session.
    // The current cookie session is renewed so the user stays signed in here.
    private static async Task<Results<NoContent, ValidationProblem>> ChangePasswordAsync(
        ChangePasswordRequest request, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, UserSessions sessions)
    {
        if (request.NewPassword == request.CurrentPassword)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["newPassword"] = ["The new password must be different from the current one."],
            });
        }

        AppUser user = (await users.FindByIdAsync(http.User.GetUserId()))!;
        IdentityResult result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);

        if (!result.Succeeded)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [result.Errors.Any(e => e.Code == "PasswordMismatch") ? "currentPassword" : "newPassword"] =
                    result.Errors.Select(e => e.Description).ToArray(),
            });
        }

        sessions.CloseConnections(user.Id);

        var cookie = await http.AuthenticateAsync(IdentityConstants.ApplicationScheme);

        if (cookie.Succeeded)
        {
            await signIn.RefreshSignInAsync(user);
        }

        return TypedResults.NoContent();
    }

    private static MyProfileResponse ToMyProfile(AppUser u, IFileStorage storage) =>
        new(u.UserName!, u.Email!, u.Description, u.AvatarKey is null ? null : storage.GetUrl(u.AvatarKey), u.PhoneNumber, u.ShowPhone, u.ShowEmail);
}
