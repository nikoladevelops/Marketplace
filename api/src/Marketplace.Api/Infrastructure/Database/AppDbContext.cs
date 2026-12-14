using Marketplace.Api.Domain;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Marketplace.Api.Infrastructure.Database;

// The whole schema in one place. IdentityDbContext adds the AspNet* tables (users, roles, claims...).
// IDataProtectionKeyContext stores the keys that sign cookies and tokens, so logins survive restarts.
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options), IDataProtectionKeyContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Ad> Ads => Set<Ad>();
    public DbSet<AdImage> AdImages => Set<AdImage>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatReport> ChatReports => Set<ChatReport>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<SavedAd> SavedAds => Set<SavedAd>();
    public DbSet<UserBanHistory> UserBanHistory => Set<UserBanHistory>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    // Makes parallel requests of the same user wait for each other until the current transaction ends
    // (a Postgres advisory lock). Needed where "count, then insert" must not race, like the ad limit.
    public Task LockUserAsync(string userId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({userId}))", ct);

    // The ids of a role's members, to use inside other queries:
    //   var admins = db.UserIdsInRole(Roles.Admin);  ...Select(u => new { IsAdmin = admins.Contains(u.Id) })
    // (assigned to a variable first: EF Core inlines a captured query, but cannot translate a method call).
    public IQueryable<string> UserIdsInRole(string role) =>
        UserRoles.Where(ur => Roles.Any(r => r.Id == ur.RoleId && r.Name == role)).Select(ur => ur.UserId);

    // True when an insert failed because a unique index already contains the value.
    public static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    // A row points to something deleted a moment ago (a message for an ad that was just removed).
    public static bool IsForeignKeyViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Trigram matching powers the typo-tolerant search ("smasung" finds "Samsung").
        b.HasPostgresExtension("pg_trgm");

        b.Entity<AppUser>(e =>
        {
            // Identity checks that an email is free in code, but two registrations at the same moment
            // both pass that check. Only a unique index stops the second one; with two equal emails
            // every later lookup by email (sign-in included) would fail.
            e.HasIndex(u => u.NormalizedEmail).HasDatabaseName("EmailIndex").IsUnique();
            e.Property(u => u.Description).HasMaxLength(AppUser.DescriptionMax);
            e.Property(u => u.AvatarKey).HasMaxLength(200);
            e.Property(u => u.BanReason).HasMaxLength(AppUser.BanReasonMax);
            e.Property(u => u.Status).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(u => u.Status);
            // Keep the banned user when the admin who banned them is deleted.
            e.HasOne(u => u.BannedByUser).WithMany().HasForeignKey(u => u.BannedByUserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Category>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(60);
            e.HasIndex(c => c.Name).IsUnique();
            e.HasData(SeedData.Categories);
        });

        b.Entity<Ad>(e =>
        {
            e.Property(a => a.Title).HasMaxLength(Ad.TitleMax);
            e.Property(a => a.Description).HasMaxLength(Ad.DescriptionMax);
            e.Property(a => a.Location).HasMaxLength(Ad.LocationMax);
            e.Property(a => a.Price).HasPrecision(10, 2);

            // Deleting a user deletes their ads. Categories cannot be deleted while ads use them.
            e.HasOne(a => a.Owner).WithMany(u => u.Ads).HasForeignKey(a => a.OwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.Category).WithMany().HasForeignKey(a => a.CategoryId).OnDelete(DeleteBehavior.Restrict);

            // GIN trigram indexes make ILIKE '%term%' and similarity searches fast.
            e.HasIndex(a => a.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasIndex(a => a.Description).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasIndex(a => a.Location).HasMethod("gin").HasOperators("gin_trgm_ops");

            e.HasIndex(a => a.CreatedAtUtc);
            e.HasIndex(a => a.Price);
            e.HasIndex(a => new { a.CategoryId, a.CreatedAtUtc });
            e.HasIndex(a => a.OwnerId);

            // Defense in depth: the database itself rejects nonsense values.
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Ads_Price", $"\"Price\" >= {Ad.PriceMin} AND \"Price\" <= {Ad.PriceMax}");
                t.HasCheckConstraint("CK_Ads_Latitude", "\"Latitude\" IS NULL OR (\"Latitude\" >= -90 AND \"Latitude\" <= 90)");
                t.HasCheckConstraint("CK_Ads_Longitude", "\"Longitude\" IS NULL OR (\"Longitude\" >= -180 AND \"Longitude\" <= 180)");
            });
        });

        b.Entity<AdImage>(e =>
        {
            e.Property(i => i.StorageKey).HasMaxLength(200);
            e.Property(i => i.ContentType).HasMaxLength(50);
            e.HasIndex(i => i.StorageKey).IsUnique();
            e.HasIndex(i => new { i.AdId, i.SortOrder });
            e.HasOne(i => i.Owner).WithMany().HasForeignKey(i => i.OwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.Ad).WithMany(a => a.Images).HasForeignKey(i => i.AdId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.Property(m => m.Body).HasMaxLength(ChatMessage.BodyMax);
            e.HasOne(m => m.Sender).WithMany().HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(m => m.Receiver).WithMany().HasForeignKey(m => m.ReceiverId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(m => m.Ad).WithMany().HasForeignKey(m => m.AdId).OnDelete(DeleteBehavior.Cascade);

            // Thread lookups (both directions) and the unread badge.
            e.HasIndex(m => new { m.AdId, m.SenderId, m.ReceiverId, m.Id });
            e.HasIndex(m => new { m.ReceiverId, m.ReadAtUtc });
            e.HasIndex(m => m.SenderId);
            e.ToTable(t => t.HasCheckConstraint("CK_ChatMessages_NotSelf", "\"SenderId\" <> \"ReceiverId\""));
        });

        b.Entity<ChatReport>(e =>
        {
            e.Property(r => r.Description).HasMaxLength(ChatReport.DescriptionMax);
            e.Property(r => r.Reason).HasConversion<string>().HasMaxLength(32);
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.ActionTaken).HasConversion<string>().HasMaxLength(16);

            e.HasOne(r => r.Reporter).WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.ReportedUser).WithMany().HasForeignKey(r => r.ReportedUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.Ad).WithMany().HasForeignKey(r => r.AdId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(r => r.ReviewedByAdmin).WithMany().HasForeignKey(r => r.ReviewedByAdminId).OnDelete(DeleteBehavior.SetNull);

            // One report per reporter per thread; the database enforces it even under races.
            e.HasIndex(r => new { r.ReporterId, r.AdId, r.ReportedUserId }).IsUnique();
            e.HasIndex(r => new { r.ReportedUserId, r.Status });
            e.HasIndex(r => new { r.Status, r.CreatedAtUtc });
        });

        b.Entity<UserBlock>(e =>
        {
            e.HasKey(x => new { x.BlockerId, x.BlockedId });
            e.HasIndex(x => x.BlockedId);
            e.HasOne(x => x.Blocker).WithMany().HasForeignKey(x => x.BlockerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Blocked).WithMany().HasForeignKey(x => x.BlockedId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("CK_UserBlocks_NotSelf", "\"BlockerId\" <> \"BlockedId\""));
        });

        b.Entity<SavedAd>(e =>
        {
            e.HasKey(x => new { x.UserId, x.AdId });
            e.HasIndex(x => new { x.UserId, x.SavedAtUtc });
            e.HasIndex(x => x.AdId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Ad).WithMany().HasForeignKey(x => x.AdId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<UserBanHistory>(e =>
        {
            e.Property(h => h.Action).HasConversion<string>().HasMaxLength(16);
            e.Property(h => h.Reason).HasMaxLength(AppUser.BanReasonMax);
            e.HasIndex(h => new { h.UserId, h.PerformedAtUtc });
            e.HasOne(h => h.User).WithMany().HasForeignKey(h => h.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(h => h.AdminUser).WithMany().HasForeignKey(h => h.AdminUserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<IdentityRole>().HasData(SeedData.Roles);
    }
}
