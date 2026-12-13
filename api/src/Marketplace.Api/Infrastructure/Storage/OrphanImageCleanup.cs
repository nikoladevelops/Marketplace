using Marketplace.Api.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Infrastructure.Storage;

// Every hour: delete uploads older than a day that were never attached to an ad
// (the user uploaded pictures and then abandoned the form).
public sealed class OrphanImageCleanup(IServiceScopeFactory scopes, ILogger<OrphanImageCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));

        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Orphan image cleanup failed; will retry next hour.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

        DateTime cutoff = DateTime.UtcNow.AddDays(-1);
        var orphans = await db.AdImages.Where(i => i.AdId == null && i.CreatedAtUtc < cutoff).Take(500).ToListAsync(ct);

        db.AdImages.RemoveRange(orphans);
        await db.SaveChangesAsync(ct);

        foreach (var image in orphans)
        {
            await storage.DeleteAsync(image.StorageKey, ct);
        }

        if (orphans.Count > 0)
        {
            logger.LogInformation("Deleted {Count} unused uploads.", orphans.Count);
        }

        return orphans.Count;
    }
}
