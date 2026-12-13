using Marketplace.Api.Domain;
using Marketplace.Api.Features.Auth;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Ads;

public static class AdEndpoints
{
    public const int DefaultPageSize = 24, MaxPageSize = 48;

    // Minimum pg_trgm word similarity for a fuzzy match (0 = anything, 1 = exact).
    private const double FuzzyThreshold = 0.3;

    public static void MapAdEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/ads").WithTags("Ads");

        group.MapGet("/", SearchAsync).WithName("SearchAds");
        group.MapGet("/by-ids", GetByIdsAsync).WithName("GetAdsByIds");
        group.MapGet("/{id:int}", GetAsync).WithName("GetAd");
        group.MapPost("/", CreateAsync).WithName("CreateAd").Produces<AdDetails>(201).ProducesValidationProblem().ProducesProblem(409).RequireAuthorization();
        group.MapPut("/{id:int}", UpdateAsync).WithName("UpdateAd").Produces<AdDetails>().ProducesValidationProblem().ProducesProblem(403).ProducesProblem(404).RequireAuthorization();
        group.MapDelete("/{id:int}", DeleteAsync).WithName("DeleteAd").Produces(204).ProducesProblem(403).ProducesProblem(404).RequireAuthorization();
    }

    private static async Task<Ok<PagedResult<AdSummary>>> SearchAsync(
        [AsParameters] AdSearchQuery query, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize, DefaultPageSize, MaxPageSize);

        IQueryable<Ad> ads = db.Ads.AsNoTracking().PubliclyVisible();
        string? term = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim();

        if (term is not null)
        {
            string like = AdQueries.LikeContains(term);

            // Substring match on title/description, or a fuzzy (typo-tolerant) match on the title.
            ads = ads.Where(a =>
                EF.Functions.ILike(a.Title, like, @"\")
                || EF.Functions.ILike(a.Description, like, @"\")
                || EF.Functions.TrigramsWordSimilarity(term, a.Title) >= FuzzyThreshold);
        }

        if (query.CategoryId is > 0)
        {
            ads = ads.Where(a => a.CategoryId == query.CategoryId);
        }

        if (!string.IsNullOrWhiteSpace(query.Location))
        {
            string like = AdQueries.LikeContains(query.Location.Trim());
            ads = ads.Where(a => EF.Functions.ILike(a.Location, like, @"\"));
        }

        decimal? min = query.MinPrice, max = query.MaxPrice;

        if (min > max)
        {
            (min, max) = (max, min);
        }

        if (min is not null)
        {
            ads = ads.Where(a => a.Price >= min);
        }

        if (max is not null)
        {
            ads = ads.Where(a => a.Price <= max);
        }

        AdSort sort = query.Sort ?? (term is null ? AdSort.Newest : AdSort.Relevance);

        ads = sort switch
        {
            AdSort.Oldest => ads.OrderBy(a => a.CreatedAtUtc).ThenBy(a => a.Id),
            AdSort.Cheapest => ads.OrderBy(a => a.Price).ThenByDescending(a => a.Id),
            AdSort.MostExpensive => ads.OrderByDescending(a => a.Price).ThenByDescending(a => a.Id),
            AdSort.Relevance when term is not null => ads
                .OrderByDescending(a => EF.Functions.TrigramsWordSimilarity(term, a.Title))
                .ThenByDescending(a => a.CreatedAtUtc),
            _ => ads.OrderByDescending(a => a.CreatedAtUtc).ThenByDescending(a => a.Id),
        };

        int total = await ads.CountAsync(ct);
        var items = await ads.Skip((page - 1) * pageSize).Take(pageSize).ToSummariesAsync(storage, ct);

        return TypedResults.Ok(new PagedResult<AdSummary>(items, page, pageSize, total));
    }

    // Used by "recently viewed": returns the ads that still exist and are visible, in the requested order.
    private static async Task<Ok<List<AdSummary>>> GetByIdsAsync(
        [FromQuery] int[] ids, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var wanted = ids.Where(i => i > 0).Distinct().Take(60).ToList();

        if (wanted.Count == 0)
        {
            return TypedResults.Ok(new List<AdSummary>());
        }

        var found = await db.Ads.AsNoTracking().PubliclyVisible()
            .Where(a => wanted.Contains(a.Id))
            .ToSummariesAsync(storage, ct);

        var byId = found.ToDictionary(a => a.Id);

        return TypedResults.Ok(wanted.Where(byId.ContainsKey).Select(i => byId[i]).ToList());
    }

    private static async Task<Results<Ok<AdDetails>, ProblemHttpResult>> GetAsync(
        int id, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string? viewerId = http.User.FindUserId();
        bool viewerIsAdmin = http.User.IsAdmin();

        var ad = await db.Ads.AsNoTracking()
            .VisibleTo(viewerId, viewerIsAdmin)
            .Where(a => a.Id == id)
            .Select(a => new
            {
                Ad = a,
                CategoryName = a.Category.Name,
                Images = a.Images.OrderBy(i => i.SortOrder).Select(i => new { i.Id, i.StorageKey }).ToList(),
                Owner = new { a.Owner.UserName, a.Owner.AvatarKey, a.Owner.PhoneNumber, a.Owner.ShowPhone, a.Owner.Email, a.Owner.ShowEmail, a.Owner.CreatedAtUtc },
            })
            .FirstOrDefaultAsync(ct);

        if (ad is null)
        {
            return TypedResults.Problem(statusCode: 404, title: "Not Found", detail: "This ad does not exist or was removed.");
        }

        bool isOwner = viewerId == ad.Ad.OwnerId;
        bool signedIn = viewerId is not null;

        var owner = new AdOwnerResponse(
            ad.Owner.UserName!,
            ad.Owner.AvatarKey is null ? null : storage.GetUrl(ad.Owner.AvatarKey),
            ContactVisibility.Resolve(ad.Owner.PhoneNumber, ad.Owner.ShowPhone, isOwner, viewerIsAdmin, signedIn, ContactVisibility.CensorPhone),
            ContactVisibility.Resolve(ad.Owner.Email, ad.Owner.ShowEmail, isOwner, viewerIsAdmin, signedIn, ContactVisibility.CensorEmail),
            ad.Owner.CreatedAtUtc);

        return TypedResults.Ok(new AdDetails(
            ad.Ad.Id, ad.Ad.Title, ad.Ad.Description, ad.Ad.Price, ad.Ad.Location, ad.Ad.Latitude, ad.Ad.Longitude,
            ad.Ad.CategoryId, ad.CategoryName, ad.Ad.CreatedAtUtc, ad.Ad.UpdatedAtUtc,
            ad.Images.Select(i => new AdImageResponse(i.Id, storage.GetUrl(i.StorageKey))).ToList(),
            owner,
            CanEdit: isOwner || viewerIsAdmin));
    }

    private static async Task<IResult> CreateAsync(
        AdWriteRequest request, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string userId = http.User.GetUserId();

        // The limit depends on the role: 20 for sellers, 40 for premium. Role claims are current:
        // a role change rotates the security stamp, which ends older sessions.
        int max = AuthEndpoints.MaxAdsFor(http.User);

        if (await db.Ads.CountAsync(a => a.OwnerId == userId, ct) >= max)
        {
            return Problems.Conflict("ad_limit_reached", $"You can have at most {max} ads. Delete one or upgrade to Premium.");
        }

        if (await ValidateReferencesAsync(request, userId, adId: null, db, ct) is { } invalid)
        {
            return invalid;
        }

        var ad = new Ad { OwnerId = userId, CreatedAtUtc = DateTime.UtcNow };
        Apply(ad, request);
        db.Ads.Add(ad);
        await db.SaveChangesAsync(ct);

        await AttachImagesAsync(ad.Id, request.ImageIds, db, ct);
        await db.SaveChangesAsync(ct);

        var created = (await GetAsync(ad.Id, http, db, storage, ct)).Result;

        return created is Ok<AdDetails> ok
            ? TypedResults.Created($"/api/ads/{ad.Id}", ok.Value)
            : created;
    }

    private static async Task<IResult> UpdateAsync(
        int id, AdWriteRequest request, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string userId = http.User.GetUserId();
        Ad? ad = await db.Ads.Include(a => a.Images).FirstOrDefaultAsync(a => a.Id == id, ct);

        if (ad is null)
        {
            return Problems.NotFound("This ad does not exist.");
        }

        // Ownership check: only the owner or an admin may change an ad.
        if (ad.OwnerId != userId && !http.User.IsAdmin())
        {
            return Problems.Forbidden("not_owner", "You can only edit your own ads.");
        }

        // Images must belong to the ad's owner (also when an admin edits).
        if (await ValidateReferencesAsync(request, ad.OwnerId, ad.Id, db, ct) is { } invalid)
        {
            return invalid;
        }

        Apply(ad, request);
        ad.UpdatedAtUtc = DateTime.UtcNow;

        // Images that are no longer referenced are deleted (row and file).
        var removed = ad.Images.Where(i => !request.ImageIds.Contains(i.Id)).ToList();
        db.AdImages.RemoveRange(removed);

        await AttachImagesAsync(ad.Id, request.ImageIds, db, ct);
        await db.SaveChangesAsync(ct);

        foreach (var image in removed)
        {
            await storage.DeleteAsync(image.StorageKey, ct);
        }

        return (await GetAsync(id, http, db, storage, ct)).Result;
    }

    private static async Task<IResult> DeleteAsync(int id, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string userId = http.User.GetUserId();
        Ad? ad = await db.Ads.Include(a => a.Images).FirstOrDefaultAsync(a => a.Id == id, ct);

        if (ad is null)
        {
            return Problems.NotFound("This ad does not exist.");
        }

        if (ad.OwnerId != userId && !http.User.IsAdmin())
        {
            return Problems.Forbidden("not_owner", "You can only delete your own ads.");
        }

        var keys = ad.Images.Select(i => i.StorageKey).ToList();

        // Images, chat messages and reports about the ad are removed by ON DELETE CASCADE.
        db.Ads.Remove(ad);
        await db.SaveChangesAsync(ct);

        // Files are deleted after the database commit: a failed commit must not lose pictures.
        foreach (string key in keys)
        {
            await storage.DeleteAsync(key, ct);
        }

        return TypedResults.NoContent();
    }

    private static void Apply(Ad ad, AdWriteRequest r)
    {
        ad.Title = r.Title.Trim();
        ad.Description = r.Description.Trim();
        ad.Price = decimal.Round(r.Price, 2);
        ad.Location = r.Location.Trim();
        ad.Latitude = r.Latitude;
        ad.Longitude = r.Longitude;
        ad.CategoryId = r.CategoryId;
    }

    // Checks what data annotations cannot: the category exists and every image id is an upload
    // of this owner that is not used by another ad.
    private static async Task<IResult?> ValidateReferencesAsync(AdWriteRequest r, string ownerId, int? adId, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Id == r.CategoryId, ct))
        {
            return Problems.Validation("categoryId", "Select a valid category.");
        }

        if (r.ImageIds.Distinct().Count() != r.ImageIds.Length)
        {
            return Problems.Validation("imageIds", "The same image is listed twice.");
        }

        int usable = await db.AdImages.CountAsync(i =>
            r.ImageIds.Contains(i.Id) && i.OwnerId == ownerId && (i.AdId == null || i.AdId == adId), ct);

        return usable == r.ImageIds.Length
            ? null
            : Problems.Validation("imageIds", "One or more images do not exist or belong to someone else. Upload them again.");
    }

    private static async Task AttachImagesAsync(int adId, Guid[] imageIds, AppDbContext db, CancellationToken ct)
    {
        var images = await db.AdImages.Where(i => imageIds.Contains(i.Id)).ToListAsync(ct);

        foreach (var image in images)
        {
            image.AdId = adId;
            image.SortOrder = Array.IndexOf(imageIds, image.Id);
        }
    }
}
