using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Marketplace.Api.IntegrationTests;

// Checks the database itself, not just the API on top of it.
public sealed class SchemaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        factory.CreateClient(); // starts the app, which applies the migrations
        T result = default!;
        await factory.UseDbAsync(async db => result = await action(db));
        return result;
    }

    [Fact]
    public async Task Migrations_match_the_model()
    {
        // Fails when someone changes an entity but forgets "dotnet ef migrations add".
        bool pending = await WithDbAsync(db => Task.FromResult(db.Database.HasPendingModelChanges()));

        pending.ShouldBeFalse();
    }

    [Fact]
    public async Task Roles_categories_and_pg_trgm_are_created_by_migrations()
    {
        var roles = await WithDbAsync(db => db.Roles.Select(r => r.Name!).OrderBy(n => n).ToListAsync());
        int categories = await WithDbAsync(db => db.Categories.CountAsync());
        int trgm = await WithDbAsync(db => db.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\" FROM pg_extension WHERE extname = 'pg_trgm'").CountAsync());

        roles.ShouldBe(["Admin", "Premium", "Seller"]);
        categories.ShouldBe(9);
        trgm.ShouldBe(1);
    }

    [Fact]
    public async Task Check_constraints_reject_invalid_rows_even_without_the_api()
    {
        TestUser user = await factory.CreateUserAsync();

        await Should.ThrowAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Ads.Add(new Ad { OwnerId = user.Id, Title = "Free", Description = "Negative price is impossible.", Price = -5, Location = "Sofia", CategoryId = 1 });
            return await db.SaveChangesAsync();
        }));

        await Should.ThrowAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = user.Id, BlockedId = user.Id });
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Deleting_a_user_cascades_to_ads_images_messages_blocks_and_reports()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        await WithDbAsync(async db =>
        {
            db.ChatMessages.Add(new ChatMessage { AdId = ad.Id, SenderId = buyer.Id, ReceiverId = seller.Id, Body = "Hi" });
            db.UserBlocks.Add(new UserBlock { BlockerId = buyer.Id, BlockedId = seller.Id });
            db.ChatReports.Add(new ChatReport { AdId = ad.Id, ReporterId = buyer.Id, ReportedUserId = seller.Id, Description = "Suspicious behaviour in this chat." });
            return await db.SaveChangesAsync();
        });

        await WithDbAsync(db => db.Users.Where(u => u.Id == seller.Id).ExecuteDeleteAsync());

        (await WithDbAsync(db => db.Ads.CountAsync(a => a.Id == ad.Id))).ShouldBe(0);
        (await WithDbAsync(db => db.AdImages.CountAsync(i => i.OwnerId == seller.Id))).ShouldBe(0);
        (await WithDbAsync(db => db.ChatMessages.CountAsync(m => m.ReceiverId == seller.Id))).ShouldBe(0);
        (await WithDbAsync(db => db.UserBlocks.CountAsync(b => b.BlockedId == seller.Id))).ShouldBe(0);
        (await WithDbAsync(db => db.ChatReports.CountAsync(r => r.ReportedUserId == seller.Id))).ShouldBe(0);
        (await WithDbAsync(db => db.Users.CountAsync(u => u.Id == buyer.Id))).ShouldBe(1);
    }

    [Fact]
    public async Task A_user_can_report_the_same_thread_only_once()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        ChatReport Report() => new() { AdId = ad.Id, ReporterId = buyer.Id, ReportedUserId = seller.Id, Description = "Suspicious behaviour in this chat." };

        await WithDbAsync(async db => { db.ChatReports.Add(Report()); return await db.SaveChangesAsync(); });

        var ex = await Should.ThrowAsync<DbUpdateException>(() => WithDbAsync(async db => { db.ChatReports.Add(Report()); return await db.SaveChangesAsync(); }));
        ex.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }
}
