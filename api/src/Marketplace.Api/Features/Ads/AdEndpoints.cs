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

    public static void MapAdEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/ads").WithTags("Ads");

        group.MapGet("/", SearchAsync).WithName("SearchAds").RequireRateLimiting(RateLimits.Searches);
        group.MapGet("/by-ids", GetByIdsAsync).WithName("GetAdsByIds").RequireRateLimiting(RateLimits.Searches);
        group.MapGet("/{id:int}", GetAsync).WithName("GetAd");
        group.MapPost("/", CreateAsync).WithName("CreateAd").Produces<AdDetails>(201).ProducesValidationProblem().ProducesProblem(409).ProducesProblem(429)
            .RequireAuthorization().RequireRateLimiting(RateLimits.AdCreation);
        group.MapPut("/{id:int}", UpdateAsync).WithName("UpdateAd").Produces<AdDetails>().ProducesValidationProblem().ProducesProblem(403).ProducesProblem(404)
            .RequireAuthorization().RequireRateLimiting(RateLimits.Edits);
        group.MapDelete("/{id:int}", DeleteAsync).WithName("DeleteAd").Produces(204).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization().RequireRateLimiting(RateLimits.Edits);
    }

    private static async Task<Ok<PagedResult<AdSummary>>> SearchAsync(
        [AsParameters] AdSearchQuery query, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize, DefaultPageSize, MaxPageSize);

        IQueryable<Ad> ads = db.Ads.AsNoTracking().PubliclyVisible();
        // Cleaned like everything users type (a NUL character would make PostgreSQL reject the query),
        // and cut to a sensible length: comparing a 20 000 character text against every title is slow.
        string? term = TextRules.Cut(TextRules.CleanLine(query.Q), MaxSearchLength) is { Length: > 0 } cleaned ? cleaned : null;
        string location = TextRules.Cut(TextRules.CleanLine(query.Location), Ad.LocationMax);

        if (term is not null)
        {
            ads = ads.MatchingText(term);
        }

        if (query.CategoryId is > 0)
        {
            ads = ads.Where(a => a.CategoryId == query.CategoryId);
        }

        if (location.Length > 0)
        {
            string like = AdQueries.LikeContains(location);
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
        var admins = db.UserIdsInRole(Roles.Admin);

        var ad = await db.Ads.AsNoTracking()
            .VisibleTo(viewerId, viewerIsAdmin)
            .Where(a => a.Id == id)
            .Select(a => new
            {
                Ad = a,
                CategoryName = a.Category.Name,
                Images = a.Images.OrderBy(i => i.SortOrder).Select(i => new { i.Id, i.StorageKey }).ToList(),
                Owner = new { a.Owner.UserName, a.Owner.AvatarKey, a.Owner.PhoneNumber, a.Owner.ShowPhone, a.Owner.Email, a.Owner.ShowEmail, a.Owner.CreatedAtUtc },
                OwnerIsAdmin = admins.Contains(a.OwnerId),
            })
            .FirstOrDefaultAsync(ct);

        if (ad is null)
        {
            return TypedResults.Problem(statusCode: 404, title: "Not Found", detail: "This ad does not exist or was removed.");
        }

        bool isOwner = viewerId == ad.Ad.OwnerId;
        bool fullContact = isOwner || viewerIsAdmin;

        var owner = new AdOwnerResponse(
            ad.Owner.UserName!,
            ad.Owner.AvatarKey is null ? null : storage.GetUrl(ad.Owner.AvatarKey),
            ContactVisibility.Resolve(ad.Owner.PhoneNumber, ad.Owner.ShowPhone, fullContact, ContactVisibility.CensorPhone),
            ContactVisibility.Resolve(ad.Owner.Email, ad.Owner.ShowEmail, fullContact, ContactVisibility.CensorEmail),
            ad.Owner.CreatedAtUtc);

        return TypedResults.Ok(new AdDetails(
            ad.Ad.Id, ad.Ad.Title, ad.Ad.Description, ad.Ad.Price, ad.Ad.Location, ad.Ad.Latitude, ad.Ad.Longitude,
            ad.Ad.CategoryId, ad.CategoryName, ad.Ad.CreatedAtUtc, ad.Ad.UpdatedAtUtc,
            ad.Images.Select(i => new AdImageResponse(i.Id, storage.GetUrl(i.StorageKey))).ToList(),
            owner,
            CanEdit: isOwner || (viewerIsAdmin && !ad.OwnerIsAdmin)));
    }

    private static async Task<IResult> CreateAsync(
        AdWriteRequest request, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string userId = http.User.GetUserId();
        AdWriteRequest input = request.Cleaned();

        if (await ValidateAsync(input, db, ct) is { } invalid)
        {
            return invalid;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Without the lock, parallel requests could all pass the count check below.
        await db.LockUserAsync(userId, ct);

        // The limit depends on the role: 20 for sellers, 40 for premium. Role claims are current:
        // a role change rotates the security stamp, which ends older sessions.
        int max = AuthEndpoints.MaxAdsFor(http.User);

        if (await db.Ads.CountAsync(a => a.OwnerId == userId, ct) >= max)
        {
            return Problems.Conflict("ad_limit_reached", $"You can have at most {max} ads. Delete one or upgrade to Premium.");
        }

        var ad = new Ad { OwnerId = userId, CreatedAtUtc = DateTime.UtcNow };
        Apply(ad, input);
        db.Ads.Add(ad);
        await db.SaveChangesAsync(ct);

        if (!await ClaimImagesAsync(ad.Id, userId, input.ImageIds, db, ct))
        {
            return ImagesUnavailable(); // the transaction is rolled back when it is disposed
        }

        await transaction.CommitAsync(ct);

        var created = (await GetAsync(ad.Id, http, db, storage, ct)).Result;

        return created is Ok<AdDetails> ok
            ? TypedResults.Created($"/api/ads/{ad.Id}", ok.Value)
            : created;
    }

    private static async Task<IResult> UpdateAsync(
        int id, AdWriteRequest request, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        AdWriteRequest input = request.Cleaned();

        if (await ValidateAsync(input, db, ct) is { } invalid)
        {
            return invalid;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        Ad? ad = await db.Ads.FirstOrDefaultAsync(a => a.Id == id, ct);

        if (ad is null)
        {
            return Problems.NotFound("This ad does not exist.");
        }

        if (!await MayChangeAsync(ad.OwnerId, http, db, ct))
        {
            return Problems.Forbidden("not_owner", "You can only edit your own ads.");
        }

        // Edits, deletes and uploads of one owner take turns (see DeleteAsync): two tabs changing the
        // photos at once could otherwise deadlock, or lose a picture's file while its row stays.
        await db.LockUserAsync(ad.OwnerId, ct);

        if (!await db.Ads.AnyAsync(a => a.Id == id, ct))
        {
            return Problems.NotFound("This ad does not exist."); // deleted while we waited
        }

        Apply(ad, input);
        ad.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        // Images that are no longer listed are deleted (row now, file after the commit).
        var removed = db.AdImages.Where(i => i.AdId == ad.Id && !input.ImageIds.Contains(i.Id));
        var removedKeys = await removed.Select(i => i.StorageKey).ToListAsync(ct);
        await removed.ExecuteDeleteAsync(ct);

        // The images must belong to the ad's owner, also when an admin edits.
        if (!await ClaimImagesAsync(ad.Id, ad.OwnerId, input.ImageIds, db, ct))
        {
            return ImagesUnavailable();
        }

        await transaction.CommitAsync(ct);

        foreach (string key in removedKeys)
        {
            await storage.DeleteAsync(key, ct);
        }

        return (await GetAsync(id, http, db, storage, ct)).Result;
    }

    private static async Task<IResult> DeleteAsync(int id, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var ad = await db.Ads.Where(a => a.Id == id).Select(a => new { a.OwnerId }).FirstOrDefaultAsync(ct);

        if (ad is null)
        {
            return Problems.NotFound("This ad does not exist.");
        }

        if (!await MayChangeAsync(ad.OwnerId, http, db, ct))
        {
            return Problems.Forbidden("not_owner", "You can only delete your own ads.");
        }

        // Deleting an ad deletes its chats and the reports about them (ON DELETE CASCADE). A seller who is
        // reported for a chat about this ad must not be able to wipe the evidence before a moderator saw it.
        if (ad.OwnerId == http.User.GetUserId()
            && await db.ChatReports.AnyAsync(r => r.AdId == id && r.ReportedUserId == ad.OwnerId && r.Status == ReportStatus.Pending, ct))
        {
            return Problems.Conflict("under_review", "A chat about this ad was reported and is waiting for a moderator. You can delete the ad once it was reviewed.");
        }

        // The same lock as edits and uploads: the photo list read here is the one that gets deleted.
        await db.LockUserAsync(ad.OwnerId, ct);
        var keys = await db.AdImages.Where(i => i.AdId == id).Select(i => i.StorageKey).ToListAsync(ct);

        // Images, chat messages, reports and saved entries go with the ad (ON DELETE CASCADE).
        if (await db.Ads.Where(a => a.Id == id).ExecuteDeleteAsync(ct) == 0)
        {
            return Problems.NotFound("This ad does not exist."); // a parallel request was first
        }

        await transaction.CommitAsync(ct);

        // Files are deleted after the database commit: a failed commit must not lose pictures.
        foreach (string key in keys)
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }

        return TypedResults.NoContent();
    }

    public const int MaxSearchLength = 100;

    // The owner, or an admin for other people's ads. Admins are protected from each other like everywhere
    // else (see AdminEndpoints): one admin cannot rewrite or delete another admin's ads.
    private static async Task<bool> MayChangeAsync(string ownerId, HttpContext http, AppDbContext db, CancellationToken ct) =>
        ownerId == http.User.GetUserId()
        || (http.User.IsAdmin() && !await db.UserIdsInRole(Roles.Admin).ContainsAsync(ownerId, ct));

    private static void Apply(Ad ad, AdWriteRequest r)
    {
        ad.Title = r.Title;
        ad.Description = r.Description;
        ad.Price = decimal.Round(r.Price, 2, MidpointRounding.AwayFromZero);
        ad.Location = r.Location;
        ad.Latitude = r.Latitude;
        ad.Longitude = r.Longitude;
        ad.CategoryId = r.CategoryId;
    }

    // Checks what data annotations cannot: lengths after cleaning, links, coordinates and the category.
    private static async Task<IResult?> ValidateAsync(AdWriteRequest r, AppDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (r.Title.Length < Ad.TitleMin)
        {
            errors["title"] = [$"The title needs at least {Ad.TitleMin} visible characters."];
        }

        if (TextRules.VisibleLength(r.Description) < Ad.DescriptionMin)
        {
            errors["description"] = [$"The description needs at least {Ad.DescriptionMin} visible characters."];
        }

        if (r.Location.Length < Ad.LocationMin)
        {
            errors["location"] = [$"The location needs at least {Ad.LocationMin} visible characters."];
        }

        foreach (var (field, text, max) in new[] { ("title", r.Title, Ad.TitleMax), ("description", r.Description, Ad.DescriptionMax), ("location", r.Location, Ad.LocationMax) })
        {
            if (text.Length > max)
            {
                errors[field] = [TextRules.TooLong(max)];
            }
            else if (TextRules.ContainsLink(text))
            {
                errors[field] = ["Links are not allowed in ads. Buyers can contact you through the chat."];
            }
        }

        if (r.Latitude.HasValue != r.Longitude.HasValue)
        {
            errors["latitude"] = ["Send both latitude and longitude, or neither."];
        }

        if (r.ImageIds.Distinct().Count() != r.ImageIds.Length)
        {
            errors["imageIds"] = ["The same image is listed twice."];
        }

        if (errors.Count == 0 && !await db.Categories.AnyAsync(c => c.Id == r.CategoryId, ct))
        {
            errors["categoryId"] = ["Select a valid category."];
        }

        return errors.Count == 0 ? null : Problems.Validation(errors);
    }

    // Attaches the images to the ad with one UPDATE that only touches images of this owner which are
    // free or already on this ad. If two requests race for the same image, Postgres makes the second
    // UPDATE wait for the first, and it then finds the image taken. Returns false if any image was unavailable.
    private static async Task<bool> ClaimImagesAsync(int adId, string ownerId, Guid[] imageIds, AppDbContext db, CancellationToken ct)
    {
        int claimed = await db.AdImages
            .Where(i => imageIds.Contains(i.Id) && i.OwnerId == ownerId && (i.AdId == null || i.AdId == adId))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.AdId, adId), ct);

        if (claimed != imageIds.Length)
        {
            return false;
        }

        // The order of the ids is the display order; the first one is the main image.
        for (int order = 0; order < imageIds.Length; order++)
        {
            Guid imageId = imageIds[order];
            int sortOrder = order;
            await db.AdImages.Where(i => i.Id == imageId).ExecuteUpdateAsync(s => s.SetProperty(i => i.SortOrder, sortOrder), ct);
        }

        return true;
    }

    private static IResult ImagesUnavailable() =>
        Problems.Validation("imageIds", "One or more images do not exist, belong to someone else or are used by another ad. Upload them again.");
}
