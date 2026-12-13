using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Infrastructure.Seeding;

// Development data. Roles and categories come from the migrations (SeedData); this adds:
//   - three accounts on startup (seller, premium, admin) so you can sign in right away
//   - demo users and ads with photos, on request:  dotnet run -- seed:demo --count 30
public sealed class DevSeeder(
    AppDbContext db,
    UserManager<AppUser> users,
    IFileStorage storage,
    IHttpClientFactory httpClients,
    IConfiguration config,
    ILogger<DevSeeder> logger)
{
    public string Password => config["Seed:DevPassword"] ?? "Passw0rd!";

    public async Task SeedUsersAsync()
    {
        await EnsureUserAsync("seller", "seller@example.com", Roles.Seller);
        await EnsureUserAsync("premium", "premium@example.com", Roles.Premium);
        await EnsureUserAsync("admin", "admin@example.com", Roles.Admin);
    }

    private async Task<AppUser> EnsureUserAsync(string userName, string email, string role, Action<AppUser>? configure = null)
    {
        AppUser? user = await users.FindByNameAsync(userName);

        if (user is not null)
        {
            return user;
        }

        user = new AppUser { UserName = userName, Email = email, EmailConfirmed = true };
        configure?.Invoke(user);
        IdentityResult result = await users.CreateAsync(user, Password);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Could not create {userName}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
        }

        await users.AddToRoleAsync(user, Roles.Seller);

        if (role != Roles.Seller)
        {
            await users.AddToRoleAsync(user, role);
        }

        logger.LogInformation("Created dev user {UserName} ({Role}) with the dev password.", userName, role);

        return user;
    }

    // ---------------------------------------------------------------- demo content

    private static readonly (string Name, double Lat, double Lng)[] Cities =
    [
        ("Sofia", 42.6977, 23.3219), ("Plovdiv", 42.1354, 24.7453), ("Varna", 43.2141, 27.9147),
        ("Burgas", 42.5048, 27.4626), ("Ruse", 43.8356, 25.9657), ("Stara Zagora", 42.4258, 25.6345),
        ("Pleven", 43.4170, 24.6067),
    ];

    private static readonly (string UserName, bool Premium, string About)[] DemoUsers =
    [
        ("demo_maria", true, "Moving abroad soon, selling most of my furniture and gadgets."),
        ("demo_georgi", true, "Photographer and gamer. I upgrade often and sell the old gear."),
        ("demo_stefan", false, "Cyclist and camper. Everything is well looked after."),
        ("demo_ivana", false, "Clearing out the wardrobe and the kitchen."),
        ("demo_petar", false, "Software developer, selling spare computer parts."),
        ("demo_elena", false, "Music lover. Headphones, speakers and vinyl."),
        ("demo_nikola", false, "Small home office, upgrading equipment."),
        ("demo_radka", false, "Family of four, selling things the kids outgrew."),
    ];

    // Per category (id from SeedData): (title, photo search phrase), price range, colour for offline photos.
    // The phrases are chosen to be unambiguous in Wikimedia file titles ("bluetooth speaker", not "speaker").
    private static readonly (int Category, (string Title, string Keyword)[] Items, decimal Min, decimal Max, (byte R, byte G, byte B) Color)[] Catalog =
    [
        (1, [("Vintage oak dining table", "dining table"), ("Three-seat fabric sofa", "sofa"), ("Scandinavian armchair", "armchair"),
             ("Solid wood bookshelf", "bookshelf"), ("Retro walnut coffee table", "coffee table"), ("Corner desk with drawers", "writing desk")], 40, 900, (161, 120, 80)),
        (2, [("Electric kettle 1.7L", "electric kettle"), ("Robot vacuum cleaner", "robot vacuum"), ("Stand mixer 1000W", "stand mixer"),
             ("Air fryer 5L digital", "air fryer"), ("Steam iron ceramic soleplate", "clothes iron"), ("Espresso machine semi-automatic", "espresso machine")], 25, 450, (120, 144, 156)),
        (3, [("Leather biker jacket", "leather jacket"), ("Winter parka size L", "parka"), ("Genuine leather handbag", "handbag"),
             ("Wool overcoat charcoal", "overcoat"), ("Canvas backpack vintage style", "backpack"), ("Silk scarf floral print", "silk scarf")], 15, 250, (194, 94, 129)),
        (4, [("iPhone 12 128GB", "iphone"), ("Samsung Galaxy S21 5G", "samsung galaxy"), ("Google Pixel 6a", "google pixel"),
             ("Xiaomi Redmi Note 11", "xiaomi redmi"), ("OnePlus Nord 2", "oneplus"), ("iPhone SE 2020 64GB", "iphone se")], 120, 1200, (66, 99, 165)),
        (5, [("ThinkPad T480 i5 16GB", "thinkpad"), ("MacBook Air M1 256GB", "macbook"), ("Mechanical keyboard RGB", "mechanical keyboard"),
             ("Dell UltraSharp 27 monitor", "computer monitor"), ("RTX 3060 gaming PC", "gaming pc"), ("Logitech MX Master 3 mouse", "computer mouse")], 30, 1500, (72, 72, 96)),
        (6, [("Sony WH-1000XM4 headphones", "headphones"), ("JBL Flip 5 portable speaker", "bluetooth speaker"), ("Audio-Technica ATH-M50x", "audio-technica"),
             ("Marshall Stanmore II speaker", "marshall amplifier"), ("Apple AirPods Pro", "airpods"), ("Studio monitor pair 5 inch", "studio monitor")], 20, 400, (139, 92, 176)),
        (7, [("LG 55 inch 4K Smart TV", "television"), ("Samsung soundbar 3.1", "soundbar"), ("Full HD projector 1080p", "video projector"),
             ("PlayStation 4 Slim 1TB", "playstation 4"), ("Xbox Series S", "xbox"), ("TV wall mount full motion", "tv mount")], 35, 800, (52, 120, 130)),
        (8, [("Canon EOS 750D kit 18-55mm", "canon eos"), ("Nikon D3500 kit", "nikon d3500"), ("GoPro Hero 8 Black", "gopro"),
             ("Carbon tripod ball head", "camera tripod"), ("Godox speedlight flash", "speedlight"), ("Fujifilm Instax Mini 11", "instax")], 40, 950, (196, 140, 52)),
        (9, [("Mountain bike 26 inch", "mountain bike"), ("3-person tent waterproof", "camping tent"), ("Yoga mat 6mm TPE", "yoga mat"),
             ("Adjustable dumbbells 20kg", "dumbbells"), ("Camping stove portable", "camping stove"), ("Hiking backpack 45L", "hiking backpack")], 15, 700, (76, 150, 96)),
    ];

    private static readonly string[] Conditions =
    [
        "Barely used, kept in a smoke-free home.",
        "Used but fully working, normal signs of wear.",
        "Like new, original box and accessories included.",
        "Small cosmetic scratches, works perfectly.",
    ];

    private static readonly string[] Endings =
    [
        "Pick-up in {0}, or I can ship at your cost.",
        "Pick-up in {0}. Price is slightly negotiable.",
        "Can meet in the centre of {0}. Message me with questions.",
    ];

    // Creates `count` demo ads. With `targetUserName`, all ads go to that user; otherwise they
    // are spread over the demo users. Ad limits (20 / 40) are respected. Returns how many were made.
    public async Task<int> SeedDemoAdsAsync(int count, string? targetUserName, CancellationToken ct)
    {
        await SeedUsersAsync();
        var owners = new List<(AppUser User, int Max)>();

        if (targetUserName is not null)
        {
            AppUser user = await users.FindByNameAsync(targetUserName) ?? await users.FindByEmailAsync(targetUserName)
                ?? throw new InvalidOperationException($"User '{targetUserName}' not found. Create it first with: dotnet run -- user:create");
            owners.Add((user, MaxAdsFor(await users.GetRolesAsync(user))));
        }
        else
        {
            for (int i = 0; i < DemoUsers.Length; i++)
            {
                var (name, premium, about) = DemoUsers[i];
                AppUser user = await EnsureUserAsync(name, $"{name}@example.com", premium ? Roles.Premium : Roles.Seller, u =>
                {
                    u.Description = about;
                    u.PhoneNumber = $"08{87_000_000 + i * 1_111_111}";
                    u.ShowPhone = i % 2 == 0; // half the users show their phone, to demo both cases
                    u.ShowEmail = i % 3 == 0;
                });
                owners.Add((user, premium ? Roles.PremiumMaxAds : Roles.SellerMaxAds));
            }
        }

        Dictionary<string, int> adCounts = await db.Ads
            .Where(a => owners.Select(o => o.User.Id).Contains(a.OwnerId))
            .GroupBy(a => a.OwnerId)
            .ToDictionaryAsync(g => g.Key, g => g.Count(), ct);

        var random = new Random(42 + await db.Ads.CountAsync(ct));
        HttpClient http = httpClients.CreateClient("demo-images");
        int created = 0;

        for (int n = 0; n < count; n++)
        {
            var withRoom = owners.Where(o => adCounts.GetValueOrDefault(o.User.Id) < o.Max).ToList();

            if (withRoom.Count == 0)
            {
                logger.LogWarning("Every target user reached their ad limit; stopping after {Created} ads.", created);
                break;
            }

            AppUser owner = withRoom[random.Next(withRoom.Count)].User;
            var category = Catalog[random.Next(Catalog.Length)];
            var item = category.Items[random.Next(category.Items.Length)];
            var city = Cities[random.Next(Cities.Length)];
            decimal price = Math.Round(category.Min + (category.Max - category.Min) * (decimal)random.NextDouble());

            var ad = new Ad
            {
                OwnerId = owner.Id,
                CategoryId = category.Category,
                Title = item.Title,
                Description = $"{item.Title}. {Conditions[random.Next(Conditions.Length)]} {string.Format(Endings[random.Next(Endings.Length)], city.Name)}",
                Price = Math.Max(1, price),
                Location = city.Name,
                Latitude = Math.Round(city.Lat + (random.NextDouble() - 0.5) * 0.08, 5),
                Longitude = Math.Round(city.Lng + (random.NextDouble() - 0.5) * 0.08, 5),
                CreatedAtUtc = DateTime.UtcNow.AddMinutes(-random.Next(0, 60 * 24 * 30)),
            };

            // 1 to 3 photos. Online they come from Wikimedia Commons (LoremFlickr as a fallback); offline we draw a plain one.
            int photos = random.Next(1, 4);

            for (int p = 0; p < photos; p++)
            {
                // Seeded photos go through the same processing as uploads (resized, metadata removed).
                byte[] jpeg = await DownloadPhotoAsync(http, item.Keyword, random.Next(1, 100_000), ct)
                    ?? (await ImageProcessor.ProcessAsync(PlaceholderImage.Create(800, 600, Shade(category.Color, p)), ImageProcessor.AdPhotoSide, ct)).Jpeg!;
                string key = await storage.SaveAsync(new MemoryStream(jpeg), "ads", ImageProcessor.Extension, ct);
                ad.Images.Add(new AdImage { OwnerId = owner.Id, StorageKey = key, ContentType = ImageProcessor.ContentType, SizeBytes = jpeg.Length, SortOrder = p });
            }

            db.Ads.Add(ad);
            await db.SaveChangesAsync(ct);
            adCounts[owner.Id] = adCounts.GetValueOrDefault(owner.Id) + 1;
            created++;
            logger.LogInformation("Demo ad {N}/{Count}: {Title} by {Owner} ({Photos} photos)", n + 1, count, ad.Title, owner.UserName, photos);
        }

        return created;
    }

    private static int MaxAdsFor(IList<string> roles) => roles.Contains(Roles.Premium) || roles.Contains(Roles.Admin) ? Roles.PremiumMaxAds : Roles.SellerMaxAds;

    private static (byte, byte, byte) Shade((byte R, byte G, byte B) c, int step) =>
        ((byte)Math.Min(255, c.R + step * 30), (byte)Math.Min(255, c.G + step * 30), (byte)Math.Min(255, c.B + step * 30));

    private bool _offline;
    private readonly Dictionary<string, List<string>> _photoUrls = [];

    // 1) Wikimedia Commons: real, freely licensed photos found by keyword (no API key needed).
    // 2) LoremFlickr: keyword photos (sometimes unavailable).
    // After a complete failure we stop trying, so seeding offline stays fast.
    // Returns the photo already processed (see ImageProcessor), or null.
    private async Task<byte[]?> DownloadPhotoAsync(HttpClient http, string keyword, int seed, CancellationToken ct)
    {
        if (_offline)
        {
            return null;
        }

        string query = keyword;
        List<string> urls = [];
        bool searchReachable = true;

        try
        {
            List<string> found = await SearchWikimediaAsync(http, query, ct);

            if (found.Count > 0)
            {
                urls.Add(found[seed % found.Count]);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogDebug(ex, "Wikimedia search failed for {Query}", query);
            // An HTTP error (e.g. 429) means the network works; no response at all means offline.
            searchReachable = ex is not HttpRequestException { StatusCode: null };
        }

        urls.Add($"https://loremflickr.com/800/600/{Uri.EscapeDataString(keyword)}?lock={seed}");

        foreach (string url in urls)
        {
            try
            {
                byte[] bytes = await GetPolitelyAsync(http, url, ct);

                if (bytes.Length <= ImageProcessor.MaxUploadBytes && (await ImageProcessor.ProcessAsync(bytes, ImageProcessor.AdPhotoSide, ct)).Jpeg is { } jpeg)
                {
                    return jpeg;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                logger.LogDebug(ex, "Photo download failed: {Url}", url);
            }
        }

        if (!searchReachable)
        {
            // Not even the search request got through: we are most likely offline.
            logger.LogWarning("Photo services unreachable; using generated placeholder photos from now on.");
            _offline = true;
        }

        return null;
    }

    private DateTime _lastWikimediaRequest = DateTime.MinValue;

    // Wikimedia is a free service with rate limits: at most about one request per second,
    // and when it answers 429 (Too Many Requests) we wait as long as it asks and try once more.
    private async Task<byte[]> GetPolitelyAsync(HttpClient http, string url, CancellationToken ct)
    {
        bool wikimedia = url.Contains("wikimedia.org", StringComparison.Ordinal);

        for (int attempt = 1; ; attempt++)
        {
            if (wikimedia)
            {
                TimeSpan wait = _lastWikimediaRequest.AddSeconds(1) - DateTime.UtcNow;

                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, ct);
                }

                _lastWikimediaRequest = DateTime.UtcNow;
            }

            using HttpResponseMessage response = await http.GetAsync(url, ct);

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt == 1)
            {
                TimeSpan retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
                TimeSpan delay = retryAfter < TimeSpan.FromSeconds(30) ? retryAfter : TimeSpan.FromSeconds(30);
                logger.LogInformation("Photo service is busy; waiting {Seconds}s.", (int)delay.TotalSeconds);
                await Task.Delay(delay, ct);
                continue;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(ct);
        }
    }

    // Thumbnail URLs (about 800 px wide) of JPEG/PNG photos matching the query; cached per query.
    private async Task<List<string>> SearchWikimediaAsync(HttpClient http, string query, CancellationToken ct)
    {
        if (_photoUrls.TryGetValue(query, out List<string>? cached))
        {
            return cached;
        }

        // Only files whose TITLE contains the phrase: a looser search returns too many unrelated photos.
        var result = await SearchWikimediaOnceAsync(http, $"intitle:\"{query}\" filetype:bitmap", ct);

        _photoUrls[query] = result;
        return result;
    }

    private async Task<List<string>> SearchWikimediaOnceAsync(HttpClient http, string search, CancellationToken ct)
    {
        string url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=search&gsrnamespace=6&gsrlimit=20"
            + $"&gsrsearch={Uri.EscapeDataString(search)}&prop=imageinfo&iiprop=url|mime&iiurlwidth=800";

        using var json = System.Text.Json.JsonDocument.Parse(await GetPolitelyAsync(http, url, ct));
        var result = new List<string>();

        if (json.RootElement.TryGetProperty("query", out var q) && q.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateObject())
            {
                var info = page.Value.GetProperty("imageinfo")[0];
                string mime = info.GetProperty("mime").GetString() ?? "";

                if (mime is "image/jpeg" or "image/png" && info.TryGetProperty("thumburl", out var thumb) && thumb.GetString() is { } t)
                {
                    result.Add(t);
                }
            }
        }

        return result;
    }
}
