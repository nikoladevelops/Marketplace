namespace Marketplace.Api.Domain;

// An uploaded picture. It is created by the upload endpoint with AdId = null
// and gets attached when the owner creates or edits an ad.
public sealed class AdImage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string OwnerId { get; set; } = "";
    public AppUser Owner { get; set; } = null!;

    public int? AdId { get; set; }
    public Ad? Ad { get; set; }

    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
