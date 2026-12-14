using Microsoft.AspNetCore.Identity;

namespace Marketplace.Api.Domain;

// A registered account. IdentityUser already brings Id, UserName, Email, PhoneNumber,
// PasswordHash, SecurityStamp and lockout fields; we add profile and moderation fields.
public sealed class AppUser : IdentityUser
{
    // Letters and digits; '_', '-' and '.' only between them ("ivan.petrov", not "..." or "-ivan-").
    // Names appear in URLs, so the API and the command line both check them.
    public const string UserNamePattern = "^[a-zA-Z0-9]+([_.-][a-zA-Z0-9]+)*$";
    public const int UserNameMin = 3, UserNameMax = 15;
    public const int DescriptionMax = 250, BanReasonMax = 500;

    public static bool IsValidUserName(string name) =>
        name.Length is >= UserNameMin and <= UserNameMax && System.Text.RegularExpressions.Regex.IsMatch(name, UserNamePattern);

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
