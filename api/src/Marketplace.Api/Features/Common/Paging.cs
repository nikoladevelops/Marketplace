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
    // Deeper pages are never useful, and (page - 1) * pageSize must not overflow an int:
    // page 2,147,483,647 used to become a negative OFFSET and a 500 error.
    public const int MaxPage = 10_000;

    // Pages are 1-based. Out-of-range input is clamped instead of rejected.
    public static (int Page, int PageSize) Normalize(int? page, int? pageSize, int defaultSize, int maxSize) =>
        (Math.Clamp(page ?? 1, 1, MaxPage), Math.Clamp(pageSize ?? defaultSize, 1, maxSize));
}
