namespace Marketplace.Api.Domain;

// One listing. Images live in AdImage; the one with SortOrder 0 is the main image.
public sealed class Ad
{
    public const int TitleMin = 3, TitleMax = 35;
    public const int DescriptionMin = 20, DescriptionMax = 250;
    public const int LocationMin = 2, LocationMax = 100;
    public const int MaxImages = 4;
    public const double PriceMin = 1, PriceMax = 1_000_000;

    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Price { get; set; }
    public string Location { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }

    public string OwnerId { get; set; } = "";
    public AppUser Owner { get; set; } = null!;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public List<AdImage> Images { get; set; } = [];
}
