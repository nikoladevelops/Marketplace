using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Seeding;
using Marketplace.Api.Infrastructure.Storage;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Marketplace.Api.IntegrationTests;

// The demo seeder must work without internet (CI, trains, ...): photo downloads fail here on purpose.
public class OfflineSeedFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddHttpClient("demo-images").ConfigurePrimaryHttpMessageHandler(() => new OfflineHandler()));
    }

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("offline");
    }
}

public class SeedingTests(OfflineSeedFactory api) : IClassFixture<OfflineSeedFactory>
{
    [Fact]
    public void Placeholder_image_is_a_valid_png()
    {
        byte[] png = PlaceholderImage.Create(80, 60, (10, 120, 200));

        ImageProcessor.Detect(png).ShouldBe(ImageProcessor.Png);
    }

    [Fact]
    public async Task Demo_seeding_creates_valid_ads_with_photos_while_offline()
    {
        using var scope = api.Services.CreateScope();
        int created = await api.Service<DevSeeder>(scope).SeedDemoAdsAsync(6, null, CancellationToken.None);

        created.ShouldBe(6);
        await api.UseDbAsync(async db =>
        {
            var ads = await db.Ads.Include(a => a.Images).ToListAsync();
            ads.Count.ShouldBeGreaterThanOrEqualTo(6);
            ads.ShouldAllBe(a => a.Images.Count >= 1 && a.Images.Count <= Ad.MaxImages);
            ads.ShouldAllBe(a => a.Title.Length <= Ad.TitleMax && a.Description.Length >= Ad.DescriptionMin && a.Description.Length <= Ad.DescriptionMax);

            (await db.Users.CountAsync(u => u.UserName!.StartsWith("demo_"))).ShouldBe(8);
        });
    }

    // Fuzz of the test data itself: the seeder writes straight to the database, past the API's rules.
    // So every seeded ad goes back through the API: its owner signs in and saves it unchanged, which
    // runs all the checks a real user's ad passes (text rules, price, coordinates, photo ownership...).
    [Fact]
    public async Task Every_seeded_ad_passes_the_same_rules_as_an_ad_made_through_the_api()
    {
        using var scope = api.Services.CreateScope();
        DevSeeder seeder = api.Service<DevSeeder>(scope);
        int created = await seeder.SeedDemoAdsAsync(60, null, CancellationToken.None);
        created.ShouldBe(60);

        var ads = await api.Service<AppDbContext>(scope).Ads.AsNoTracking()
            .Select(a => new { a.Id, Owner = a.Owner!.UserName! }).ToListAsync();
        var clients = new Dictionary<string, HttpClient>();

        foreach (var ad in ads.Where(a => a.Owner.StartsWith("demo_")))
        {
            if (!clients.TryGetValue(ad.Owner, out HttpClient? client))
            {
                client = api.CreateClient();
                var login = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = ad.Owner, password = seeder.Password });
                login.StatusCode.ShouldBe(HttpStatusCode.OK, $"{ad.Owner} could not sign in");
                clients[ad.Owner] = client;
            }

            JsonElement seen = await client.GetFromJsonAsync<JsonElement>($"/api/ads/{ad.Id}");
            var same = new
            {
                title = seen.GetProperty("title").GetString(),
                description = seen.GetProperty("description").GetString(),
                price = seen.GetProperty("price").GetDecimal(),
                location = seen.GetProperty("location").GetString(),
                latitude = seen.GetProperty("latitude").GetDouble(),
                longitude = seen.GetProperty("longitude").GetDouble(),
                categoryId = seen.GetProperty("categoryId").GetInt32(),
                imageIds = seen.GetProperty("images").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToArray(),
            };

            var saved = await client.PutAsJsonAsync($"/api/ads/{ad.Id}", same);

            saved.StatusCode.ShouldBe(HttpStatusCode.OK, $"seeded ad \"{same.title}\": {await saved.Content.ReadAsStringAsync()}");
            (await saved.ReadAsync<AdDto>()).Description.ShouldBe(same.description, "the API would have stored it differently");
        }

        // And the seeded data is findable: every category it used lists its ads.
        HttpClient visitor = api.CreateClient();
        foreach (int category in DevSeeder.Catalog.Select(c => c.Category))
        {
            (await visitor.GetAsync($"/api/ads?categoryId={category}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Seeding_for_one_user_stops_at_their_ad_limit()
    {
        using var scope = api.Services.CreateScope();
        var users = api.Service<UserManager<AppUser>>(scope);
        var user = new AppUser { UserName = "limited", Email = "limited@example.com" };
        (await users.CreateAsync(user, ApiFactory.Password)).Succeeded.ShouldBeTrue();
        await users.AddToRoleAsync(user, Roles.Seller);

        int created = await api.Service<DevSeeder>(scope).SeedDemoAdsAsync(Roles.SellerMaxAds + 5, "limited", CancellationToken.None);

        created.ShouldBe(Roles.SellerMaxAds);
    }
}

// The demo catalog is hand-picked (keyword searches on Wikimedia returned unsuitable photos), so a
// typo or a copy-paste slip would only show up when someone runs the setup. Checked here instead.
public sealed class DemoCatalogTests
{
    [Fact]
    public void Every_item_fits_the_ad_rules_and_no_photo_is_used_twice()
    {
        var items = DevSeeder.Catalog.SelectMany(c => c.Items).ToArray();
        string[] photos = items.SelectMany(i => i.Photos).ToArray();

        photos.ShouldBeUnique();
        items.Select(i => i.Title).ShouldBeUnique();
        items.ShouldAllBe(i => i.Title.Length >= Ad.TitleMin && i.Title.Length <= Ad.TitleMax);
        items.ShouldAllBe(i => i.Photos.Length >= 1 && i.Photos.Length <= Ad.MaxImages);
        photos.ShouldAllBe(p => !p.Contains('/') && !p.StartsWith("File:"), "plain Commons file names, not URLs");
        DevSeeder.Catalog.ShouldAllBe(c => c.Min > 0 && c.Min < c.Max && c.Items.Length > 0);
    }
}
