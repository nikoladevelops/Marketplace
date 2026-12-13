using System.ComponentModel.DataAnnotations;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Common;
using Microsoft.AspNetCore.Mvc;

namespace Marketplace.Api.Features.Ads;

// Card shown in lists and grids.
public sealed record AdSummary(
    int Id,
    string Title,
    decimal Price,
    string Location,
    string? ImageUrl,
    int CategoryId,
    string CategoryName,
    string OwnerUserName,
    DateTime CreatedAtUtc);

public sealed record AdImageResponse(Guid Id, string Url);

public sealed record AdOwnerResponse(string UserName, string? AvatarUrl, ContactInfo? Phone, ContactInfo? Email, DateTime MemberSinceUtc);

public sealed record AdDetails(
    int Id,
    string Title,
    string Description,
    decimal Price,
    string Location,
    double? Latitude,
    double? Longitude,
    int CategoryId,
    string CategoryName,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    IReadOnlyList<AdImageResponse> Images,
    AdOwnerResponse Owner,
    bool CanEdit);

public enum AdSort { Newest, Oldest, Cheapest, MostExpensive, Relevance }

// [FromQuery(Name = ...)] keeps the URL parameters camelCase (?q=...&categoryId=...) like the JSON.
public sealed record AdSearchQuery(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "categoryId")] int? CategoryId,
    [FromQuery(Name = "location")] string? Location,
    [FromQuery(Name = "minPrice")] decimal? MinPrice,
    [FromQuery(Name = "maxPrice")] decimal? MaxPrice,
    [FromQuery(Name = "sort")] AdSort? Sort,
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "pageSize")] int? PageSize);

// Images are uploaded first (POST /api/uploads/images); the ad then references them by id.
// The first image id becomes the main image.
public sealed record AdWriteRequest(
    [property: Required, StringLength(Ad.TitleMax, MinimumLength = Ad.TitleMin)] string Title,
    [property: Required, StringLength(Ad.DescriptionMax, MinimumLength = Ad.DescriptionMin)] string Description,
    [property: Range(Ad.PriceMin, Ad.PriceMax)] decimal Price,
    [property: Required, StringLength(Ad.LocationMax, MinimumLength = Ad.LocationMin)] string Location,
    [property: Range(-90.0, 90.0)] double? Latitude,
    [property: Range(-180.0, 180.0)] double? Longitude,
    [property: Range(1, int.MaxValue, ErrorMessage = "Select a category.")] int CategoryId,
    [property: Required, MinLength(1, ErrorMessage = "Add at least one image."), MaxLength(Ad.MaxImages, ErrorMessage = "At most 4 images.")] Guid[] ImageIds)
{
    // The same request with invisible characters removed (see TextRules.Clean).
    public AdWriteRequest Cleaned() => this with
    {
        Title = TextRules.CleanLine(Title),
        Description = TextRules.Clean(Description),
        Location = TextRules.CleanLine(Location),
    };
}
