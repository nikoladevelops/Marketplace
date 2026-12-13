using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Ads;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Marketplace.Api.IntegrationTests;

// Inputs an attacker (or a buggy client) would try, and races between parallel requests.
public sealed class AdEdgeCaseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/ads?page=2147483647")]
    [InlineData("/api/ads?page=2147483647&pageSize=48")]
    [InlineData("/api/users/{user}/ads?page=2147483647")]
    [InlineData("/api/chat/conversations?page=2147483647")]
    public async Task Huge_page_numbers_return_an_empty_page_instead_of_crashing(string url)
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await user.Client.GetAsync(url.Replace("{user}", user.UserName));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // PostgreSQL refuses text containing a NUL character, so it must never reach a query.
    [Theory]
    [InlineData("/api/ads?q=%00")]
    [InlineData("/api/ads?q=phone%00")]
    [InlineData("/api/ads?location=Sofia%00")]
    [InlineData("/api/ads?q=%00&sort=Relevance")]
    public async Task Control_characters_in_a_search_are_ignored(string url)
    {
        var response = await factory.CreateClient().GetAsync(url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData("seller\0")]
    [InlineData("\0@example.com")]
    public async Task Control_characters_in_a_login_give_the_normal_wrong_password_answer(string login)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { login, password = "Wrong-Passw0rd!" });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Huge_page_numbers_in_admin_lists_do_not_crash()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);

        (await admin.Client.GetAsync("/api/admin/users?page=2147483647")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.Client.GetAsync("/api/admin/reports?page=2147483647")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // Invisible characters: right-to-left overrides make "gpj.exe" look like "exe.jpg",
    // zero-width spaces make a title that looks empty pass the length check.
    [Fact]
    public async Task Invisible_and_control_characters_are_removed_from_ads()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();
        var request = TestData.NewAd(image) with
        {
            Title = "Lamp‮​\u0007 for sale",
            Description = "Nice lamp⁦ with a\u0000 shade, barely used at all.",
            Location = "​Sofia‍",
        };

        var created = await (await seller.Client.PostAsJsonAsync("/api/ads", request)).ReadAsync<AdDto>();

        created.Title.ShouldBe("Lamp for sale");
        created.Description.ShouldBe("Nice lamp with a shade, barely used at all.");
        created.Location.ShouldBe("Sofia");
    }

    [Fact]
    public async Task A_title_made_of_invisible_characters_is_rejected()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Title = "​​​​" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("title");
    }

    // Phishing links are the most common marketplace scam ("pay the deposit here").
    [Theory]
    [InlineData("Pay the deposit at https://pay.example.com first.")]
    [InlineData("More photos on www.example.com, ask me anything.")]
    [InlineData("Order now on scam-shop.com, delivery included.")]
    [InlineData("Message me on t.me/cheapdeals for a discount.")]
    [InlineData("Short link bit.ly/x9k2 has all the details.")]
    [InlineData("Още снимки на магазин.бг, пишете ми.")]
    public async Task Links_are_not_allowed_in_ads(string description)
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Description = description });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("description");
    }

    [Theory]
    [InlineData("Node.js book, 2nd ed. Approx. 2.5 kg, e.g. for beginners.")]
    [InlineData("Size 42.5, colour black/white. Price is final.")]
    public async Task Normal_text_with_dots_is_not_mistaken_for_a_link(string description)
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Description = description });

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(42.69, null)]
    [InlineData(null, 23.32)]
    public async Task Coordinates_come_as_a_pair_or_not_at_all(double? latitude, double? longitude)
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image) with { Latitude = latitude, Longitude = longitude });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    // Two browser tabs submit ads with the same uploaded picture at the same moment.
    // Exactly one may get it; the other must fail instead of stealing it and leaving an ad without pictures.
    [Fact]
    public async Task Parallel_ads_cannot_share_one_uploaded_image()
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image, title: $"Racing ad {i}"))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest).ShouldBe(5);
        int adsWithoutImages = await CountAsync(db => db.Ads.CountAsync(a => a.OwnerId == seller.Id && !a.Images.Any()));
        adsWithoutImages.ShouldBe(0);
    }

    // Many parallel requests must not slip past the ad limit.
    [Fact]
    public async Task Parallel_ads_cannot_exceed_the_ad_limit()
    {
        TestUser seller = await factory.CreateUserAsync();
        await factory.UseDbAsync(async db =>
        {
            db.Ads.AddRange(Enumerable.Range(0, Roles.SellerMaxAds - 1).Select(i => new Ad
            {
                OwnerId = seller.Id, Title = $"Filler {i}", Description = "Filler ad used to reach the limit.", Price = 5, Location = "Sofia", CategoryId = 1,
            }));
            await db.SaveChangesAsync();
        });
        var images = new List<Guid>();
        for (int i = 0; i < 8; i++)
        {
            images.Add(await seller.Client.UploadImageAsync());
        }

        var responses = await Task.WhenAll(images.Select(id => seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(id))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        (await CountAsync(db => db.Ads.CountAsync(a => a.OwnerId == seller.Id))).ShouldBe(Roles.SellerMaxAds);
    }

    private async Task<int> CountAsync(Func<AppDbContext, Task<int>> query)
    {
        int result = 0;
        await factory.UseDbAsync(async db => result = await query(db));
        return result;
    }
}

public sealed class SearchPerformanceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // A search must be answered from the trigram indexes. If any part of the filter cannot use
    // an index, Postgres reads the whole Ads table for every search: fine with 30 ads, not with 300,000.
    [Fact]
    public async Task Text_search_uses_the_trigram_indexes()
    {
        factory.CreateClient(); // applies migrations
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        string plan = await ExplainAsync(db, db.Ads.MatchingText("phone").Select(a => a.Id));

        plan.ShouldNotContain("Disabled: true");   // a sequential scan Postgres was told to avoid
        plan.ShouldContain("IX_Ads_Title");
        plan.ShouldContain("IX_Ads_Description");
    }

    // Runs EXPLAIN on the SQL that EF Core generates, with sequential scans switched off:
    // if the plan still has to use one, no index can answer the query.
    private static async Task<string> ExplainAsync(AppDbContext db, IQueryable<int> query)
    {
        var lines = query.ToQueryString().Split('\n');
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync();
        await using (var off = new NpgsqlCommand("SET enable_seqscan = off", connection))
        {
            await off.ExecuteNonQueryAsync();
        }

        // EF Core writes parameters as header lines: -- @term='phone'
        await using var explain = new NpgsqlCommand("EXPLAIN " + string.Join('\n', lines.Where(l => !l.StartsWith("-- "))), connection);
        foreach (string header in lines.Where(l => l.StartsWith("-- @")))
        {
            int eq = header.IndexOf('=');
            explain.Parameters.AddWithValue(header[4..eq], header[(eq + 2)..^1].Replace("''", "'"));
        }

        var plan = new List<string>();
        await using var reader = await explain.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            plan.Add(reader.GetString(0));
        }

        return string.Join('\n', plan);
    }
}
