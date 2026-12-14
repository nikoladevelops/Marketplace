namespace Marketplace.Api.Domain;

// An ad a user saved with the ♥ button. Goes away with the ad or the user (ON DELETE CASCADE).
public sealed class SavedAd
{
    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;

    public int AdId { get; set; }
    public Ad Ad { get; set; } = null!;

    public DateTime SavedAtUtc { get; set; } = DateTime.UtcNow;
}
