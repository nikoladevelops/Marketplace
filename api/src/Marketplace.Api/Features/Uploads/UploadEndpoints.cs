using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Marketplace.Api.Features.Common;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Uploads;

public sealed record UploadedImageResponse(Guid Id, string Url);

// Step 1 of creating an ad: upload each picture, get an id back, then send the ids with the ad.
// Uploads that never get attached to an ad are deleted after a day by OrphanImageCleanup.
public static class UploadEndpoints
{
    // Stops one account from filling the disk with unattached uploads.
    public const int MaxPendingUploadsPerUser = 20;

    public static void MapUploadEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/uploads/images", UploadAsync).WithName("UploadImage")
            .WithTags("Uploads")
            .RequireAuthorization()
            .RequireRateLimiting(RateLimits.Uploads)
            .WithRequestSizeLimit(RequestLimits.OneImageBytes)
            // Cookie sessions use SameSite=Lax, so other sites cannot POST here with the user's cookie.
            .DisableAntiforgery();
    }

    private static async Task<Results<Created<UploadedImageResponse>, ValidationProblem, ProblemHttpResult>> UploadAsync(
        IFormFile file, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        string userId = http.User.GetUserId();

        // The slow part (decoding and re-encoding) runs before the lock.
        var (jpeg, error) = await ImageProcessor.ReadAsync(file, ImageProcessor.AdPhotoSide, ct);

        if (jpeg is null)
        {
            return Problems.Validation("file", error!);
        }

        // Without the lock, parallel uploads could all pass the count check.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUserAsync(userId, ct);

        if (await db.AdImages.CountAsync(i => i.OwnerId == userId && i.AdId == null, ct) >= MaxPendingUploadsPerUser)
        {
            return Problems.Conflict("too_many_pending_uploads", "Too many unused uploads. Finish or cancel the ad you are creating first.");
        }

        string key = await storage.SaveAsync(new MemoryStream(jpeg), "ads", ImageProcessor.Extension, ct);

        var entity = new AdImage
        {
            OwnerId = userId,
            StorageKey = key,
            ContentType = ImageProcessor.ContentType,
            SizeBytes = jpeg.Length,
        };

        db.AdImages.Add(entity);

        await storage.DeleteIfFailsAsync(key, async () =>
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        });

        return TypedResults.Created(storage.GetUrl(key), new UploadedImageResponse(entity.Id, storage.GetUrl(key)));
    }
}
