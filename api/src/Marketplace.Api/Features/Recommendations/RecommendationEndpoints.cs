using System.ComponentModel.DataAnnotations;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Ads;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Recommendations;

// The browser keeps the "recently viewed" list (newest first) and sends it here.
public sealed record RecommendationRequest([property: MaxLength(50)] int[] ViewedAdIds, int? Limit);

// "Similar to what you looked at", same scoring as the old app:
//   category affinity (recent views weigh more) x3, price within ±35% of the median x1, same location x0.4,
//   then the top two categories are interleaved so one category does not take over the strip.
public static class RecommendationEndpoints
{
    public static void MapRecommendationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/recommendations", RecommendAsync).WithName("GetRecommendations").WithTags("Recommendations")
            .RequireRateLimiting(RateLimits.Searches);
    }

    private static async Task<Ok<List<AdSummary>>> RecommendAsync(
        RecommendationRequest request, HttpContext http, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        int limit = Math.Clamp(request.Limit ?? 15, 1, 20);
        var viewedIds = (request.ViewedAdIds ?? []).Where(i => i > 0).Distinct().Take(50).ToList();

        if (viewedIds.Count == 0)
        {
            return TypedResults.Ok(new List<AdSummary>());
        }

        var viewed = await db.Ads.AsNoTracking()
            .Where(a => viewedIds.Contains(a.Id))
            .Select(a => new { a.Id, a.CategoryId, a.Price, a.Location })
            .ToDictionaryAsync(a => a.Id, ct);

        var categoryScores = new Dictionary<int, double>();
        var prices = new List<decimal>();
        var locations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < viewedIds.Count; i++)
        {
            if (!viewed.TryGetValue(viewedIds[i], out var ad))
            {
                continue;
            }

            categoryScores[ad.CategoryId] = categoryScores.GetValueOrDefault(ad.CategoryId) + Math.Pow(0.85, i);
            prices.Add(ad.Price);
            locations[ad.Location.Trim()] = locations.GetValueOrDefault(ad.Location.Trim()) + 1;
        }

        if (categoryScores.Count == 0)
        {
            return TypedResults.Ok(new List<AdSummary>());
        }

        var topCategories = categoryScores.OrderByDescending(kv => kv.Value).Take(2).Select(kv => kv.Key).ToList();
        prices.Sort();
        decimal median = prices[prices.Count / 2];
        decimal low = median * 0.65m, high = median * 1.35m;
        string? dominantLocation = locations.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault();

        IQueryable<Ad> candidatesQuery = db.Ads.AsNoTracking().PubliclyVisible()
            .Where(a => topCategories.Contains(a.CategoryId) && !viewedIds.Contains(a.Id));

        if (http.User.FindUserId() is { } me)
        {
            candidatesQuery = candidatesQuery.Where(a => a.OwnerId != me);
        }

        var candidates = await candidatesQuery.OrderByDescending(a => a.CreatedAtUtc).Take(60).ToSummariesAsync(storage, ct);
        double maxScore = categoryScores.Values.Max();

        var scored = candidates
            .Select(c => new
            {
                Ad = c,
                Score = 3.0 * categoryScores.GetValueOrDefault(c.CategoryId) / maxScore
                        + (c.Price >= low && c.Price <= high ? 1.0 : 0.0)
                        + (string.Equals(c.Location, dominantLocation, StringComparison.OrdinalIgnoreCase) ? 0.4 : 0.0),
            })
            .OrderByDescending(x => x.Score).ThenByDescending(x => x.Ad.CreatedAtUtc)
            .Select(x => x.Ad)
            .ToList();

        // Round-robin over the two top categories.
        var buckets = topCategories.Select(cat => new Queue<AdSummary>(scored.Where(a => a.CategoryId == cat))).ToList();
        var result = new List<AdSummary>(limit);

        while (result.Count < limit && buckets.Any(b => b.Count > 0))
        {
            foreach (var bucket in buckets.Where(b => b.Count > 0))
            {
                if (result.Count < limit)
                {
                    result.Add(bucket.Dequeue());
                }
            }
        }

        return TypedResults.Ok(result);
    }
}
