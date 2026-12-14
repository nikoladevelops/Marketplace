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

    // Per category (id from SeedData): items with their photos (all of the same object), price range,
    // colour for offline photos.
    // The photos are specific, freely licensed files on Wikimedia Commons, picked by hand: a keyword
    // search returned unrelated and even inappropriate pictures (old nude studies for "dumbbells").
    internal static readonly (int Category, (string Title, string[] Photos)[] Items, decimal Min, decimal Max, (byte R, byte G, byte B) Color)[] Catalog =
    [
        (1,
         [
             ("Half-moon mahogany side table", ["Drop-leaf dining table MET DP205015.jpg"]),
             ("Modern sofa with side table", ["Cansado sofa by Charlotte Perriand (CP-SOFA).jpg"]),
             ("Classic wooden armchair", ["Armchair, Eastern Massachusetts or coastal New Hampshire, c. 1740-1760, maple, rush - Dallas Museum of Art - DSC04750.jpg"]),
             ("Solid wood bookshelf", ["Part of a bookshelf containing books by ancient philosophers (1.1).jpg"]),
             ("Glass coffee table walnut base", ["Isamu Noguchi, Coffee table, 1959 (5646039032).jpg", "Noguchi Coffee Table (2599969608).jpg"]),
             ("Lacquered writing desk", ["England Chinoiserie style writing desk 01.jpg", "England Chinoiserie style writing desk 02.jpg"]),
         ], 40, 900, (161, 120, 80)),
        (2,
         [
             ("Electric kettle 1.7L", ["Electric kettle (LRM 20200521 132339-hdr).jpg"]),
             ("Robot vacuum cleaner", ["Somlos S1 Robot Vacuum Cleaner.png"]),
             ("Stand mixer 1000W", ["Sunbeam Heritage Mixmaster Stand Mixer.jpg"]),
             ("Air fryer 5L digital", ["Air Fryer 5458.jpg"]),
             ("Steam iron ceramic soleplate", ["Clothes iron on ironing board.jpg"]),
             ("Espresso machine semi-automatic", ["RANCILIO SILVIA espresso machine.jpg"]),
         ], 25, 450, (120, 144, 156)),
        (3,
         [
             ("Leather biker jacket", ["Leather jacket golden era.jpg"]),
             ("Denim jacket size M", ["Denim Jacket (51079649933).jpg"]),
             ("Genuine leather satchel bag", ["Leather handbag by Les cuirs d'Agathe (DSC07738).jpg"]),
             ("Mechanical wristwatch leather strap", ["Citizen wristwatch.jpg"]),
             ("Men's leather ankle boots 43", ["Leather boots men's.jpg"]),
             ("Plaid wool winter jacket", ["Polo Ralph Lauren winter jacket, red and black plaid.jpg"]),
         ], 15, 250, (194, 94, 129)),
        (4,
         [
             ("Retro iPhone collection 2G 3G 4", ["Original iPhone - iPhone 3G - iPhone 4 - Flickr - Yutaka Tsutano.jpg", "IPhone, iPod touch 1G and iPhone 3G.jpg"]),
             ("Samsung Galaxy S23 Ultra 512GB", ["Samsung Galaxy S23 Ultra, 512 GB, Lavender mit S-Pen 20230416 HOF00335 RAW-Export cens.png", "Samsung Galaxy S23 Ultra, 512 GB, Lavender 20230416 HOF00318 RAW-Export cens.png"]),
             ("Google Pixel 6 and Pixel 8", ["Google Pixel 6 Sorta Seafoam and 8 Rose rear bottom-left.jpg"]),
             ("Xiaomi Redmi Note 4 32GB", ["Xiaomi Redmi Note 4 Back.jpg"]),
             ("OnePlus 5T 64GB", ["Oneplus 5T front OLED screen.jpg"]),
             ("iPhone SE 2020 64GB red", ["IPhone SE 4.7\" product red front.jpg", "IPhone SE 4.7\" product red back.jpg"]),
         ], 120, 1200, (66, 99, 165)),
        (5,
         [
             ("ThinkPad T450s i5 8GB", ["ThinkPad T450s.png"]),
             ("MacBook Air 15 inch M2", ["Macbook Air 15 inch - 1.jpg"]),
             ("Mechanical keyboard custom keycaps", ["2018 Bay Area Mechanical Keyboard Meetup (31007851737).jpg"]),
             ("24 inch office monitor", ["Average Computer Monitor.png"]),
             ("RTX 3060 gaming PC", ["Avant-Tower-Gaming-PC.png"]),
             ("Wireless mouse", ["Amazon Basics Wireless Computer Mouse.jpg"]),
         ], 30, 1500, (72, 72, 96)),
        (6,
         [
             ("Bose QuietComfort headphones", ["Bose QuietComfort 25 Acoustic Noise Cancelling Headphones with Carry Case.jpg"]),
             ("JBL Flip portable speaker", ["JBL Flip 3 bluetooth speaker (DSCF2653).jpg"]),
             ("Audio-Technica headphones", ["Audio-technica ATH-S120C.jpg"]),
             ("Vinyl turntable with cartridge", ["Thorens TD125 MkII + Audio Technica AT1009 Tonearm (8205447674).jpg"]),
             ("Apple AirPods with case", ["Second generation AirPods.jpg", "AirPods (2).jpg"]),
             ("Yamaha studio monitor 5 inch", ["Yamaha HS50M studio monitor.jpg"]),
         ], 20, 400, (139, 92, 176)),
        (7,
         [
             ("Flat screen TV 40 inch", ["A flat-screen television.jpg"]),
             ("Soundbar with subwoofer", ["Sierra-Plus-Dolby-Atmos-Soundbar.jpg"]),
             ("Nintendo Switch with Joy-Cons", ["Nintendo-Switch-Console-Docked-wJoyConRB.jpg"]),
             ("Blu-ray player", ["Philips BDP2180 Blu-ray player.jpg"]),
             ("PlayStation 4 Slim 1TB", ["PlayStation 4 Slim 8504.jpg"]),
             ("Xbox One with Kinect", ["Microsoft-Xbox-One-Console-wKinect.png"]),
         ], 35, 800, (52, 120, 130)),
        (8,
         [
             ("Canon EOS 5D Mark II with 50mm", ["Canon EOS 5D Mark II with 50mm 1.4 edit1.jpg"]),
             ("Nikon D3500 kit", ["Nikon D3500.jpg", "Nikon D3500 (crop filter retouch).jpg"]),
             ("GoPro Hero 4 Silver", ["Cyclisme & GoPro - GoPro Hero 4 (15).JPG", "Cyclisme & GoPro - GoPro Hero 4 (14).JPG"]),
             ("Aluminium camera tripod", ["Velbon Sherpa 600R camera tripod.jpg"]),
             ("Nikon speedlight flash", ["SpeedLight SB700p2.jpg", "Nikon SpeedLight SB700 rear view.jpg"]),
             ("Fujifilm Instax Mini", ["Instax (24970563).jpeg"]),
         ], 40, 950, (196, 140, 52)),
        (9,
         [
             ("Mountain bike 26 inch", ["Mountain bicycle.jpg"]),
             ("3-person tent waterproof", ["Large family camping tent.jpg"]),
             ("Yoga mat 6mm", ["Gaim Yoga Mat 6 2019-05-15.jpg"]),
             ("Dumbbell set with plates", ["Dumbbells - Hanteln (3211594364).jpg"]),
             ("Camping stove portable", ["Utilization of A gas cartridge camping stove.jpg"]),
             ("Aluminium road bike 56cm", ["Simplon Lumen (road bicycle).jpg"]),
         ], 15, 700, (76, 150, 96)),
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
        // Every catalog item once, in random order, before any item repeats.
        var deck = Catalog.SelectMany(c => c.Items.Select(item => (Category: c, Item: item))).ToArray();
        random.Shuffle(deck);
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
            var (category, item) = deck[n % deck.Length];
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

            // The item's photos from Wikimedia Commons. One that fails (a file renamed on Commons) is left
            // out: a plain coloured picture next to real photos looks broken. Only an item without any
            // photo (offline) gets drawn placeholders.
            var photos = new List<byte[]>();

            foreach (string photo in item.Photos)
            {
                if (await DownloadPhotoAsync(http, photo, ct) is { } downloaded)
                {
                    photos.Add(downloaded);
                }
            }

            if (photos.Count == 0)
            {
                for (int p = 0; p < item.Photos.Length; p++)
                {
                    photos.Add((await ImageProcessor.ProcessAsync(PlaceholderImage.Create(800, 600, Shade(category.Color, p)), ImageProcessor.AdPhotoSide, ct)).Jpeg!);
                }
            }

            for (int p = 0; p < photos.Count; p++)
            {
                string key = await storage.SaveAsync(new MemoryStream(photos[p]), "ads", ImageProcessor.Extension, ct);
                ad.Images.Add(new AdImage { OwnerId = owner.Id, StorageKey = key, ContentType = ImageProcessor.ContentType, SizeBytes = photos[p].Length, SortOrder = p });
            }

            db.Ads.Add(ad);
            await db.SaveChangesAsync(ct);
            adCounts[owner.Id] = adCounts.GetValueOrDefault(owner.Id) + 1;
            created++;
            logger.LogInformation("Demo ad {N}/{Count}: {Title} by {Owner} (photos: {Photos})", n + 1, count, ad.Title, owner.UserName, photos.Count);
        }

        return created;
    }

    private static int MaxAdsFor(IList<string> roles) => roles.Contains(Roles.Premium) || roles.Contains(Roles.Admin) ? Roles.PremiumMaxAds : Roles.SellerMaxAds;

    private static (byte, byte, byte) Shade((byte R, byte G, byte B) c, int step) =>
        ((byte)Math.Min(255, c.R + step * 30), (byte)Math.Min(255, c.G + step * 30), (byte)Math.Min(255, c.B + step * 30));

    private bool _offline;
    private readonly Dictionary<string, byte[]> _photos = [];

    // Downloads one Commons file (about 800 px wide) and processes it like an upload: resized,
    // metadata removed. Returns null when it fails; after a network failure we stop trying, so
    // seeding offline stays fast.
    private async Task<byte[]?> DownloadPhotoAsync(HttpClient http, string fileName, CancellationToken ct)
    {
        if (_offline)
        {
            return null;
        }

        if (_photos.TryGetValue(fileName, out byte[]? cached))
        {
            return cached;
        }

        string url = $"https://commons.wikimedia.org/wiki/Special:FilePath/{Uri.EscapeDataString(fileName)}?width=800";

        try
        {
            byte[] bytes = await GetPolitelyAsync(http, url, ct);
            byte[]? jpeg = bytes.Length <= ImageProcessor.MaxUploadBytes
                ? (await ImageProcessor.ProcessAsync(bytes, ImageProcessor.AdPhotoSide, ct)).Jpeg
                : null;

            if (jpeg is not null)
            {
                _photos[fileName] = jpeg;
            }

            return jpeg;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogDebug(ex, "Photo download failed: {Url}", url);

            // No response at all (not even an HTTP error such as 404): we are most likely offline.
            if (ex is HttpRequestException { StatusCode: null } or TaskCanceledException)
            {
                logger.LogWarning("Wikimedia Commons is unreachable; using generated placeholder photos from now on.");
                _offline = true;
            }

            return null;
        }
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
}
