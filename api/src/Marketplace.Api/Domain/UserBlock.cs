namespace Marketplace.Api.Domain;

// Blocker no longer receives messages from Blocked (and vice versa).
public sealed class UserBlock
{
    public string BlockerId { get; set; } = "";
    public AppUser Blocker { get; set; } = null!;

    public string BlockedId { get; set; } = "";
    public AppUser Blocked { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
