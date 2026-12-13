using System.Net.Http.Json;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

public sealed class RecommendationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Recommends_similar_ads_but_not_viewed_or_own_ones()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser viewer = await factory.CreateUserAsync();
        AdDto viewedPhone = await seller.Client.CreateAdAsync(title: "iPhone 12", categoryId: 4, price: 400);
        AdDto similarPhone = await seller.Client.CreateAdAsync(title: "Pixel 7", categoryId: 4, price: 380);
        AdDto sofa = await seller.Client.CreateAdAsync(title: "Grey sofa", categoryId: 1, price: 300);
        AdDto viewersOwnPhone = await viewer.Client.CreateAdAsync(title: "My old phone", categoryId: 4, price: 390);

        var response = await viewer.Client.PostAsJsonAsync("/api/recommendations", new { viewedAdIds = new[] { viewedPhone.Id } });
        var ids = (await response.ReadAsync<List<AdSummaryDto>>()).Select(a => a.Id).ToList();

        ids.ShouldContain(similarPhone.Id);
        ids.ShouldNotContain(viewedPhone.Id);
        ids.ShouldNotContain(sofa.Id);
        ids.ShouldNotContain(viewersOwnPhone.Id);
    }

    [Fact]
    public async Task Recently_viewed_lookup_skips_deleted_ads_and_keeps_order()
    {
        TestUser seller = await factory.CreateUserAsync();
        AdDto first = await seller.Client.CreateAdAsync(title: "First");
        AdDto second = await seller.Client.CreateAdAsync(title: "Second");
        AdDto deleted = await seller.Client.CreateAdAsync(title: "Deleted");
        await seller.Client.DeleteAsync($"/api/ads/{deleted.Id}");

        var ads = await (await factory.CreateClient().GetAsync($"/api/ads/by-ids?ids={second.Id}&ids={deleted.Id}&ids={first.Id}")).ReadAsync<List<AdSummaryDto>>();

        ads.Select(a => a.Title).ShouldBe(["Second", "First"]);
    }
}
