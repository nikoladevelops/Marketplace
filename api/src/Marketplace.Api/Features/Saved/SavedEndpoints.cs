using Marketplace.Api.Domain;
using Marketplace.Api.Features.Ads;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Saved;

// The ♥ list: ads a user wants to find again. Stored with the account, so it follows them to every device.
// Ads that are deleted disappear from it (cascade); ads of suspended sellers are hidden like everywhere else.
public static class SavedEndpoints
{
    // Enough for any real buyer, and it keeps the "ids" answer small.
    public const int MaxSaved = 200;

    public static void MapSavedEndpoints(this IEndpointRouteBuilder app)
    {
        var saved = app.MapGroup("/api/me/saved").WithTags("Saved").RequireAuthorization();
        saved.MapGet("/", ListAsync).WithName("GetSavedAds");
        saved.MapGet("/ids", IdsAsync).WithName("GetSavedAdIds");
        saved.MapPut("/{adId:int}", SaveAsync).WithName("SaveAd").Produces(204).ProducesProblem(404).ProducesProblem(409)
            .RequireRateLimiting(RateLimits.ChatActions);
        saved.MapDelete("/{adId:int}", UnsaveAsync).WithName("UnsaveAd").Produces(204).RequireRateLimiting(RateLimits.ChatActions);
    }

    private static IQueryable<SavedAd> Mine(AppDbContext db, HttpContext http)
    {
        string userId = http.User.GetUserId();
        return db.SavedAds.AsNoTracking().Where(s => s.UserId == userId && s.Ad.Owner.Status == AccountStatus.Active);
    }

    private static async Task<Ok<PagedResult<AdSummary>>> ListAsync(
        int? page, int? pageSize, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize, 12, 48);
        var saved = Mine(db, http).OrderByDescending(s => s.SavedAtUtc).ThenByDescending(s => s.AdId);

        int total = await saved.CountAsync(ct);
        var items = await saved.Skip((p - 1) * size).Take(size).Select(s => s.Ad).ToSummariesAsync(storage, ct);

        return TypedResults.Ok(new PagedResult<AdSummary>(items, p, size, total));
    }

    // Which ads show a filled ♥: one small request instead of a flag on every ad in every list.
    private static async Task<Ok<List<int>>> IdsAsync(HttpContext http, AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await Mine(db, http).Select(s => s.AdId).ToListAsync(ct));

    private static async Task<IResult> SaveAsync(int adId, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        string userId = http.User.GetUserId();

        if (!await db.Ads.PubliclyVisible().AnyAsync(a => a.Id == adId, ct))
        {
            return Problems.NotFound("This ad does not exist.");
        }

        // Counting and adding must not race (two tabs saving at once), like the other per-user limits.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUserAsync(userId, ct);

        if (await db.SavedAds.AnyAsync(s => s.UserId == userId && s.AdId == adId, ct))
        {
            return TypedResults.NoContent();
        }

        if (await db.SavedAds.CountAsync(s => s.UserId == userId, ct) >= MaxSaved)
        {
            return Problems.Conflict("saved_limit", $"You can save up to {MaxSaved} ads. Remove some first.");
        }

        db.SavedAds.Add(new SavedAd { UserId = userId, AdId = adId });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<NoContent> UnsaveAsync(int adId, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        string userId = http.User.GetUserId();
        await db.SavedAds.Where(s => s.UserId == userId && s.AdId == adId).ExecuteDeleteAsync(ct);
        return TypedResults.NoContent();
    }
}
