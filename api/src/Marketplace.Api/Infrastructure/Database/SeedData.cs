using Marketplace.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace Marketplace.Api.Infrastructure.Database;

// Reference data that every environment needs. It is written into the migrations
// (HasData), so a fresh database has roles and categories without running a seeder.
// The ids and stamps are fixed on purpose: random values would create a new migration every time.
internal static class SeedData
{
    public static readonly IdentityRole[] Roles =
    [
        new() { Id = "0f8fad5b-d9cb-469f-a165-70867728950e", Name = Domain.Roles.Seller, NormalizedName = "SELLER", ConcurrencyStamp = "seller" },
        new() { Id = "7c9e6679-7425-40de-944b-e07fc1f90ae7", Name = Domain.Roles.Premium, NormalizedName = "PREMIUM", ConcurrencyStamp = "premium" },
        new() { Id = "c9bf9e57-1685-4c89-bafb-ff5af830be8a", Name = Domain.Roles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "admin" },
    ];

    public static readonly Category[] Categories =
    [
        new() { Id = 1, Name = "Furniture" },
        new() { Id = 2, Name = "Home Appliances" },
        new() { Id = 3, Name = "Fashion & Accessories" },
        new() { Id = 4, Name = "Smartphones" },
        new() { Id = 5, Name = "Computers & Laptops" },
        new() { Id = 6, Name = "Audio & Headphones" },
        new() { Id = 7, Name = "TV & Home Entertainment" },
        new() { Id = 8, Name = "Cameras & Photography" },
        new() { Id = 9, Name = "Sports & Outdoors" },
    ];
}
