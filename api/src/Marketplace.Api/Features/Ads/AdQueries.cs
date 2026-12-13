using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Ads;

// Reusable query pieces, shared by the ad list, profiles and recommendations.
public static class AdQueries
{
    // Ads of banned users are hidden from everyone except the owner and admins.
    public static IQueryable<Ad> VisibleTo(this IQueryable<Ad> ads, string? viewerId, bool viewerIsAdmin) =>
        viewerIsAdmin
            ? ads
            : ads.Where(a => a.Owner.Status == AccountStatus.Active || a.OwnerId == viewerId);

    public static IQueryable<Ad> PubliclyVisible(this IQueryable<Ad> ads) =>
        ads.Where(a => a.Owner.Status == AccountStatus.Active);

    // Projection runs in SQL: only the columns a card needs are read.
    public static async Task<List<AdSummary>> ToSummariesAsync(this IQueryable<Ad> ads, IFileStorage storage, CancellationToken ct)
    {
        var rows = await ads
            .Select(a => new
            {
                a.Id,
                a.Title,
                a.Price,
                a.Location,
                MainImageKey = a.Images.OrderBy(i => i.SortOrder).Select(i => i.StorageKey).FirstOrDefault(),
                a.CategoryId,
                CategoryName = a.Category.Name,
                OwnerUserName = a.Owner.UserName!,
                a.CreatedAtUtc,
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new AdSummary(r.Id, r.Title, r.Price, r.Location,
                r.MainImageKey is null ? null : storage.GetUrl(r.MainImageKey),
                r.CategoryId, r.CategoryName, r.OwnerUserName, r.CreatedAtUtc))
            .ToList();
    }

    // Escapes % and _ so a user searching for "50%" does not match everything.
    public static string LikeContains(string term) =>
        "%" + term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
}
