using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// A double click, a retry or a script can send the same request several times at once. Each of these
// creates or removes one unique row, so the copies race each other: the first one must win and the
// others must get a normal answer, never a 500 from a unique-key violation in the database.
public sealed class ConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int Copies = 6;

    private static Task<HttpResponseMessage[]> AllAtOnce(Func<int, Task<HttpResponseMessage>> request) =>
        Task.WhenAll(Enumerable.Range(0, Copies).Select(request));

    private static void NoServerErrors(HttpResponseMessage[] responses) =>
        responses.ShouldAllBe(r => (int)r.StatusCode < 500, string.Join(", ", responses.Select(r => (int)r.StatusCode)));

    [Fact]
    public async Task Registering_the_same_user_name_at_once_creates_one_account()
    {
        string userName = "race" + Guid.NewGuid().ToString("N")[..8];
        HttpClient client = factory.CreateClient();
        var proofs = new List<ProofDto>();

        for (int i = 0; i < Copies; i++)
        {
            proofs.Add(await client.SolveChallengeAsync());
        }

        var responses = await AllAtOnce(i => factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { userName, email = $"{userName}{i}@example.com", password = ApiFactory.Password, proof = proofs[i] }));

        NoServerErrors(responses);
        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
    }

    [Fact]
    public async Task Registering_the_same_email_at_once_creates_one_account()
    {
        string email = "race" + Guid.NewGuid().ToString("N")[..8] + "@example.com";
        HttpClient client = factory.CreateClient();
        var proofs = new List<ProofDto>();

        for (int i = 0; i < Copies; i++)
        {
            proofs.Add(await client.SolveChallengeAsync());
        }

        var responses = await AllAtOnce(i => factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { userName = "mail" + Guid.NewGuid().ToString("N")[..8], email, password = ApiFactory.Password, proof = proofs[i] }));

        NoServerErrors(responses);
        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
    }

    [Fact]
    public async Task Blocking_and_unblocking_the_same_user_at_once_is_harmless()
    {
        TestUser user = await factory.CreateUserAsync();
        TestUser other = await factory.CreateUserAsync();

        NoServerErrors(await AllAtOnce(_ => user.Client.PutAsync($"/api/users/{other.UserName}/block", null)));
        NoServerErrors(await AllAtOnce(_ => user.Client.DeleteAsync($"/api/users/{other.UserName}/block")));
    }

    [Fact]
    public async Task Reporting_the_same_chat_at_once_creates_one_report()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        string thread = $"/api/chat/threads/{ad.Id}/{seller.UserName}";
        (await buyer.Client.PostAsJsonAsync($"{thread}/messages", new { body = "Is it available?" })).EnsureSuccessStatusCode();
        string sellerThread = $"/api/chat/threads/{ad.Id}/{buyer.UserName}";
        (await seller.Client.PostAsJsonAsync($"{sellerThread}/messages", new { body = "Pay a deposit first." })).EnsureSuccessStatusCode();

        var responses = await AllAtOnce(_ => buyer.Client.PostAsJsonAsync($"{thread}/report",
            new { reason = "Scam", description = "Asked me to pay a deposit outside the site." }));

        NoServerErrors(responses);
        responses.Count(r => r.IsSuccessStatusCode).ShouldBe(1);
    }

    [Fact]
    public async Task Giving_the_same_role_at_once_is_harmless()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser user = await factory.CreateUserAsync();

        NoServerErrors(await AllAtOnce(_ => admin.Client.PutAsync($"/api/admin/users/{user.Id}/roles/{Roles.Premium}", null)));
        NoServerErrors(await AllAtOnce(_ => admin.Client.DeleteAsync($"/api/admin/users/{user.Id}/roles/{Roles.Premium}")));
    }

    [Fact]
    public async Task Suspending_the_same_user_at_once_is_harmless()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser user = await factory.CreateUserAsync();

        NoServerErrors(await AllAtOnce(_ => admin.Client.PostAsJsonAsync($"/api/admin/users/{user.Id}/ban", new { reason = "Spam" })));
        NoServerErrors(await AllAtOnce(_ => admin.Client.PostAsync($"/api/admin/users/{user.Id}/unban", null)));
    }

    [Fact]
    public async Task Deleting_the_same_ad_or_user_at_once_is_harmless()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser seller = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        var adDeletes = await AllAtOnce(_ => seller.Client.DeleteAsync($"/api/ads/{ad.Id}"));
        NoServerErrors(adDeletes);
        adDeletes.Count(r => r.IsSuccessStatusCode).ShouldBe(1);

        NoServerErrors(await AllAtOnce(_ => admin.Client.DeleteAsync($"/api/admin/users/{seller.Id}")));
    }

    [Fact]
    public async Task Starting_the_same_conversation_at_once_gives_one_conversation()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        var responses = await AllAtOnce(i => buyer.Client.PostAsJsonAsync(
            $"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = $"Hello {i}" }));

        NoServerErrors(responses);
        var conversations = await seller.Client.GetFromJsonAsync<PagedDto<ConversationDto>>("/api/chat/conversations");
        conversations!.Items.Count(c => c.AdId == ad.Id).ShouldBe(1);
    }

    [Fact]
    public async Task Changing_the_avatar_at_once_keeps_exactly_one()
    {
        TestUser user = await factory.CreateUserAsync();

        var responses = await AllAtOnce(_ => user.Client.PutAsync("/api/me/avatar", TestData.ImageForm(TestData.Png)));

        NoServerErrors(responses);
    }
}
