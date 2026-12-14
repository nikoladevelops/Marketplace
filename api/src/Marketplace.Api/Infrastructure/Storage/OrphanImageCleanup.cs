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

    // In batches of 500, until none are left: a busy day can leave more than one batch.
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

        DateTime cutoff = DateTime.UtcNow.AddDays(-1);
        int deleted = 0;
        List<string> keys;

        do
        {
            // One statement that deletes and returns what it deleted. The second "AdId" IS NULL is checked
            // again on rows a parallel request just attached to an ad: those stay, and so do their files.
            keys = await db.Database.SqlQuery<string>($"""
                DELETE FROM "AdImages"
                WHERE "Id" IN (SELECT "Id" FROM "AdImages" WHERE "AdId" IS NULL AND "CreatedAtUtc" < {cutoff} ORDER BY "Id" LIMIT 500)
                  AND "AdId" IS NULL
                RETURNING "StorageKey" AS "Value"
                """).ToListAsync(ct);

            foreach (string key in keys)
            {
                await storage.DeleteAsync(key, ct);
            }

            deleted += keys.Count;
        }
        while (keys.Count == 500);

        if (deleted > 0)
        {
            logger.LogInformation("Deleted {Count} unused uploads.", deleted);
        }

        return deleted;
    }
}
