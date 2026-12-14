using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Saved;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// Buyers keep a list of ads they like (the ♥ button), stored with the account so it works on every device.
public sealed class SavedAdsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, int adId) => client.PutAsync($"/api/me/saved/{adId}", null);

    private static async Task<List<int>> IdsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<int>>("/api/me/saved/ids"))!;

    [Fact]
    public async Task Saving_is_repeatable_newest_first_and_can_be_undone()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto first = await seller.Client.CreateAdAsync("Oak table");
        AdDto second = await seller.Client.CreateAdAsync("Pine chair");

        (await SaveAsync(buyer.Client, first.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SaveAsync(buyer.Client, second.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SaveAsync(buyer.Client, first.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent); // twice is fine

        var page = await buyer.Client.GetFromJsonAsync<PagedDto<AdSummaryDto>>("/api/me/saved");
        page!.Items.Select(a => a.Id).ShouldBe([second.Id, first.Id]);
        (await IdsAsync(buyer.Client)).ShouldBe([second.Id, first.Id], ignoreOrder: true);

        (await buyer.Client.DeleteAsync($"/api/me/saved/{first.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await buyer.Client.DeleteAsync($"/api/me/saved/{first.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await IdsAsync(buyer.Client)).ShouldBe([second.Id]);
    }

    [Fact]
    public async Task Each_user_sees_only_their_own_list()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        TestUser other = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        await SaveAsync(buyer.Client, ad.Id);

        (await IdsAsync(other.Client)).ShouldBeEmpty();
        (await factory.CreateClient().GetAsync("/api/me/saved")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_missing_ad_cannot_be_saved()
    {
        TestUser buyer = await factory.CreateUserAsync();

        (await SaveAsync(buyer.Client, 999_999)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // A deleted ad leaves the list; a suspended seller's ad is hidden like everywhere else.
    [Fact]
    public async Task Deleted_and_hidden_ads_leave_the_list()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();
        TestUser banned = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto deleted = await seller.Client.CreateAdAsync();
        AdDto hidden = await banned.Client.CreateAdAsync();
        AdDto kept = await seller.Client.CreateAdAsync();

        foreach (var ad in new[] { deleted, hidden, kept })
        {
            (await SaveAsync(buyer.Client, ad.Id)).EnsureSuccessStatusCode();
        }

        (await seller.Client.DeleteAsync($"/api/ads/{deleted.Id}")).EnsureSuccessStatusCode();
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{banned.Id}/ban", new { reason = "Spam" })).EnsureSuccessStatusCode();

        var page = await buyer.Client.GetFromJsonAsync<PagedDto<AdSummaryDto>>("/api/me/saved");
        page!.Items.Select(a => a.Id).ShouldBe([kept.Id]);
        page.TotalCount.ShouldBe(1);
        (await IdsAsync(buyer.Client)).ShouldBe([kept.Id]);
        (await SaveAsync(buyer.Client, hidden.Id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_list_has_a_limit()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto extra = await seller.Client.CreateAdAsync();

        // A full list, written straight to the database: creating that many ads through the API is slow.
        await factory.UseDbAsync(async db =>
        {
            for (int i = 0; i < SavedEndpoints.MaxSaved; i++)
            {
                var ad = new Ad { Title = $"Ad {i}", Description = "A description long enough.", Price = 10, Location = "Sofia", OwnerId = seller.Id, CategoryId = 1 };
                db.Ads.Add(ad);
                db.SavedAds.Add(new SavedAd { UserId = buyer.Id, Ad = ad });
            }

            await db.SaveChangesAsync();
        });

        var response = await SaveAsync(buyer.Client, extra.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ProblemCodeAsync()).ShouldBe("saved_limit");
    }
}
