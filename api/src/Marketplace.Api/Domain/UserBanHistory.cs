namespace Marketplace.Api.Domain;

// Append-only audit log of bans and unbans.
public sealed class UserBanHistory
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;

    public BanAction Action { get; set; }
    public string? Reason { get; set; }

    // Null when the admin account was deleted later; the log row stays.
    public string? AdminUserId { get; set; }
    public AppUser? AdminUser { get; set; }

    public DateTime PerformedAtUtc { get; set; } = DateTime.UtcNow;
}

public enum BanAction { Ban, Unban }
