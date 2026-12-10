using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Infrastructure.Database;

// Empty for now. Entities (ads, categories, users) arrive in the next steps.
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
}
