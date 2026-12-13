using Marketplace.Api.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Categories;

public sealed record CategoryResponse(int Id, string Name);

public static class CategoryEndpoints
{
    public static void MapCategoryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/categories", async (AppDbContext db, CancellationToken ct) =>
                TypedResults.Ok(await db.Categories.AsNoTracking()
                    .OrderBy(c => c.Name)
                    .Select(c => new CategoryResponse(c.Id, c.Name))
                    .ToListAsync(ct)))
            .WithTags("Categories")
            .WithName("GetCategories");
    }
}
