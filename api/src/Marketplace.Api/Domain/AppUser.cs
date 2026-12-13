using Microsoft.AspNetCore.Identity;

namespace Marketplace.Api.Domain;

// A registered account. IdentityUser already brings Id, UserName, Email, PhoneNumber,
// PasswordHash, SecurityStamp and lockout fields; we add profile and moderation fields.
public sealed class AppUser : IdentityUser
{
    public string? Description { get; set; }

    // Storage key of the profile picture (see IFileStorage), not a URL.
    public string? AvatarKey { get; set; }

    // Contact details are private unless the owner opts in.
    public bool ShowEmail { get; set; }
    public bool ShowPhone { get; set; }

    public AccountStatus Status { get; set; } = AccountStatus.Active;
    public string? BanReason { get; set; }
    public DateTime? BannedAtUtc { get; set; }
    public string? BannedByUserId { get; set; }
    public AppUser? BannedByUser { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<Ad> Ads { get; set; } = [];
}

public enum AccountStatus
{
    Active,
    Banned
}
