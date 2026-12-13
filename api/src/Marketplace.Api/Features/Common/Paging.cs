using System.ComponentModel.DataAnnotations;

namespace Marketplace.Api.Features.Common;

// Every list endpoint returns this shape, so the clients need one pagination component.
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    // [Required] so the OpenAPI document (and the generated TypeScript type) marks it as always present.
    [Required]
    public int TotalPages { get; init; } = TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public static class Paging
{
    // Pages are 1-based. Out-of-range input is clamped instead of rejected.
    public static (int Page, int PageSize) Normalize(int? page, int? pageSize, int defaultSize, int maxSize) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? defaultSize, 1, maxSize));
}
