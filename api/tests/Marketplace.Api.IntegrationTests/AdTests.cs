using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.IntegrationTests;

public sealed class AdTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Creating_an_ad_requires_sign_in()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/ads", TestData.NewAd(Guid.NewGuid()));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Seller_creates_an_ad_and_anyone_can_view_it()
    {
        TestUser seller = await factory.CreateUserAsync();

        AdDto created = await seller.Client.CreateAdAsync(title: "Vintage oak table", categoryId: 1, price: 250.5m);
        var anonymous = await factory.CreateClient().GetAsync($"/api/ads/{created.Id}");
        AdDto viewed = await anonymous.ReadAsync<AdDto>();

        viewed.Title.ShouldBe("Vintage oak table");
        viewed.Price.ShouldBe(250.5m);
        viewed.Images.Count.ShouldBe(1);
        viewed.Owner.UserName.ShouldBe(seller.UserName);
        viewed.CanEdit.ShouldBeFalse();
        created.CanEdit.ShouldBeTrue();
    }

    [Theory]
    [InlineData("ab", "Long enough description here.", 10, 4)]           // title too short
    [InlineData("Valid title", "too short", 10, 4)]                      // description too short
    [InlineData("Valid title", "Long enough description here.", 0, 4)]   // price below 1
    [InlineData("Valid title", "Long enough description here.", 10, 999)] // category does not exist
    public async Task Invalid_ads_are_rejected_with_400(string title, string description, decimal price, int categoryId)
    {
        TestUser seller = await factory.CreateUserAsync();
        Guid image = await seller.Client.UploadImageAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", new
        {
            title, description, price, location = "Sofia", categoryId, imageIds = new[] { image },
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_ad_needs_at_least_one_image()
    {
        TestUser seller = await factory.CreateUserAsync();

        var response = await seller.Client.PostAsJsonAsync("/api/ads", new
        {
            title = "No pictures", description = "This ad has no pictures at all.", price = 10, location = "Sofia", categoryId = 1, imageIds = Array.Empty<Guid>(),
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cannot_use_someone_elses_uploaded_image()
    {
        TestUser victim = await factory.CreateUserAsync();
        TestUser attacker = await factory.CreateUserAsync();
        Guid victimsImage = await victim.Client.UploadImageAsync();

        var response = await attacker.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(victimsImage));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("imageIds");
    }

    [Fact]
    public async Task Only_the_owner_can_edit_or_delete()
    {
        TestUser owner = await factory.CreateUserAsync();
        TestUser stranger = await factory.CreateUserAsync();
        AdDto ad = await owner.Client.CreateAdAsync();
        Guid strangersImage = await stranger.Client.UploadImageAsync();

        var edit = await stranger.Client.PutAsJsonAsync($"/api/ads/{ad.Id}", TestData.NewAd(strangersImage, title: "Hacked"));
        var delete = await stranger.Client.DeleteAsync($"/api/ads/{ad.Id}");

        edit.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Owner_can_edit_replace_images_and_the_old_file_is_deleted()
    {
        TestUser owner = await factory.CreateUserAsync();
        AdDto ad = await owner.Client.CreateAdAsync();
        string oldFile = ad.Images[0].Url;
        Guid newImage = await owner.Client.UploadImageAsync();

        var edit = await owner.Client.PutAsJsonAsync($"/api/ads/{ad.Id}", TestData.NewAd(newImage, title: "Updated title"));
        AdDto updated = await edit.ReadAsync<AdDto>();

        updated.Title.ShouldBe("Updated title");
        updated.Images.Single().Id.ShouldBe(newImage);
        (await factory.CreateClient().GetAsync(oldFile)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_can_edit_and_delete_any_ad()
    {
        TestUser owner = await factory.CreateUserAsync();
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await owner.Client.CreateAdAsync();

        var edit = await admin.Client.PutAsJsonAsync($"/api/ads/{ad.Id}", TestData.NewAd(ad.Images[0].Id, title: "Fixed by admin"));
        var delete = await admin.Client.DeleteAsync($"/api/ads/{ad.Id}");

        edit.StatusCode.ShouldBe(HttpStatusCode.OK);
        delete.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deleting_an_ad_removes_its_image_files()
    {
        TestUser owner = await factory.CreateUserAsync();
        AdDto ad = await owner.Client.CreateAdAsync();
        HttpClient anonymous = factory.CreateClient();
        (await anonymous.GetAsync(ad.Images[0].Url)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await owner.Client.DeleteAsync($"/api/ads/{ad.Id}");

        (await anonymous.GetAsync(ad.Images[0].Url)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sellers_are_limited_to_20_ads_and_premium_to_40()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser premium = await factory.CreateUserAsync(Roles.Premium);

        // Fill both accounts directly in the database (faster than 60 HTTP calls).
        await factory.UseDbAsync(async db =>
        {
            db.Ads.AddRange(Enumerable.Range(0, Roles.SellerMaxAds).Select(i => FillerAd(seller.Id, i)));
            db.Ads.AddRange(Enumerable.Range(0, Roles.SellerMaxAds).Select(i => FillerAd(premium.Id, i)));
            await db.SaveChangesAsync();
        });

        Guid sellerImage = await seller.Client.UploadImageAsync();
        Guid premiumImage = await premium.Client.UploadImageAsync();

        var sellerResponse = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(sellerImage));
        var premiumResponse = await premium.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(premiumImage));

        sellerResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await sellerResponse.ProblemCodeAsync()).ShouldBe("ad_limit_reached");
        premiumResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Ads_of_banned_users_are_hidden_except_from_the_owner_and_admins()
    {
        TestUser owner = await factory.CreateUserAsync();
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await owner.Client.CreateAdAsync(title: "Banned owner item");

        await factory.UseDbAsync(async db =>
        {
            await db.Users.Where(u => u.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, AccountStatus.Banned));
        });

        (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.Client.GetAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var search = await (await factory.CreateClient().GetAsync("/api/ads?q=Banned%20owner")).ReadAsync<PagedDto<AdSummaryDto>>();
        search.Items.ShouldNotContain(a => a.Id == ad.Id);
    }

    [Fact]
    public async Task Contact_details_are_censored_for_visitors_and_shown_to_signed_in_users()
    {
        TestUser owner = await factory.CreateUserAsync(phone: "0888123456", showPhone: true);
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await owner.Client.CreateAdAsync();

        AdDto asVisitor = await (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();
        AdDto asBuyer = await (await buyer.Client.GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();

        asVisitor.Owner.Phone!.IsCensored.ShouldBeTrue();
        asVisitor.Owner.Phone.Value.ShouldBe("•••••••456");
        asBuyer.Owner.Phone.ShouldBe(new ContactDto("0888123456", false));
        asBuyer.Owner.Email.ShouldBeNull(); // ShowEmail is off by default
    }

    private static Ad FillerAd(string ownerId, int i) => new()
    {
        OwnerId = ownerId, Title = $"Filler {i}", Description = "Filler ad used to reach the limit.", Price = 5, Location = "Sofia", CategoryId = 1,
    };
}

// Search needs its own database so other tests' ads do not change the results.
public sealed class AdSearchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Search_tolerates_typos_and_filters_by_category_price_and_location()
    {
        TestUser seller = await factory.CreateUserAsync();
        await seller.Client.CreateAdAsync(title: "Samsung Galaxy S21", categoryId: 4, price: 300, location: "Sofia");
        await seller.Client.CreateAdAsync(title: "iPhone 12 128GB", categoryId: 4, price: 450, location: "Varna");
        await seller.Client.CreateAdAsync(title: "Oak dining table", categoryId: 1, price: 200, location: "Sofia");
        HttpClient client = factory.CreateClient();

        async Task<List<string>> Titles(string query) =>
            (await (await client.GetAsync("/api/ads?" + query)).ReadAsync<PagedDto<AdSummaryDto>>()).Items.Select(a => a.Title).ToList();

        (await Titles("q=smasung")).ShouldBe(["Samsung Galaxy S21"]);          // typo, found by trigram similarity
        (await Titles("q=dining")).ShouldBe(["Oak dining table"]);             // substring
        (await Titles("categoryId=4&sort=Cheapest")).ShouldBe(["Samsung Galaxy S21", "iPhone 12 128GB"]);
        (await Titles("minPrice=250&maxPrice=400")).ShouldBe(["Samsung Galaxy S21"]);
        (await Titles("location=varna")).ShouldBe(["iPhone 12 128GB"]);
        (await Titles("q=%25")).ShouldBeEmpty();                                // "%" is a literal, not a wildcard
    }

    [Fact]
    public async Task Paging_is_clamped_and_reports_totals()
    {
        var page = await (await factory.CreateClient().GetAsync("/api/ads?page=-5&pageSize=1000")).ReadAsync<PagedDto<AdSummaryDto>>();

        page.Page.ShouldBe(1);
        page.PageSize.ShouldBe(48);
    }
}
