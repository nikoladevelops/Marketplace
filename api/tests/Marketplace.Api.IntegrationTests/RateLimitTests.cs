using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// Separate API instances with low limits, so only these tests trip the rate limiter.

public sealed class LowLoginLimitFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings) => settings["RateLimits:AuthPerMinute"] = "3";
}

public sealed class LoginRateLimitTests(LowLoginLimitFactory factory) : IClassFixture<LowLoginLimitFactory>
{
    [Fact]
    public async Task Login_attempts_are_rate_limited_and_a_fake_forwarded_ip_does_not_help()
    {
        HttpClient client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            // An attacker pretends to be a different client every time. The header is only trusted
            // from a known reverse proxy, so all attempts still count against the real address.
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { login = "someone", password = "Whatever-1!" }),
            };
            request.Headers.Add("X-Forwarded-For", $"203.0.113.{i + 1}");
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.Unauthorized);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }
}

public sealed class LowLimitsFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings)
    {
        settings["RateLimits:MessagesPerMinute"] = "3";
        settings["RateLimits:SearchesPerMinute"] = "3";
        settings["RateLimits:AdsPerHour"] = "2";
        settings["RateLimits:EditsPerMinute"] = "3";
    }
}

public sealed class RateLimitTests(LowLimitsFactory factory) : IClassFixture<LowLimitsFactory>
{
    [Fact]
    public async Task Sending_messages_is_rate_limited_per_user()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        var statuses = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            var response = await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = $"Message {i}" });
            statuses.Add(response.StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.OK);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    // Every edit takes locks and rewrites rows (and files): a script must not send thousands a minute.
    [Fact]
    public async Task Editing_the_profile_is_rate_limited_per_user()
    {
        TestUser user = await factory.CreateUserAsync();
        var statuses = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            var response = await user.Client.PutAsJsonAsync("/api/me/profile", new { description = $"About me {i}", phoneNumber = (string?)null, showPhone = false, showEmail = false });
            statuses.Add(response.StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.OK);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    // Search is the most expensive public query, so a bot must not be able to hammer it.
    [Fact]
    public async Task Searching_is_rate_limited()
    {
        HttpClient visitor = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            statuses.Add((await visitor.GetAsync($"/api/ads?q=bike{i}")).StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.OK);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    // The refusal is a normal problem response: a code, a message in the user's language and when to retry.
    [Fact]
    public async Task A_refused_request_says_why_and_when_to_try_again()
    {
        // Signed in: counted per account, so the visitor test above keeps its own budget.
        HttpClient client = (await factory.CreateUserAsync()).Client;
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("bg");
        HttpResponseMessage response = null!;

        for (int i = 0; i < 5; i++)
        {
            response = await client.GetAsync($"/api/ads?q=lamp{i}");
        }

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await response.ProblemCodeAsync()).ShouldBe("rate_limited");
        (await response.Content.ReadAsStringAsync()).ShouldContain("Твърде много заявки");
        response.Headers.RetryAfter.ShouldNotBeNull();
    }

    // Deleting and re-posting the same ad over and over would keep it at the top of "Newest".
    [Fact]
    public async Task Creating_ads_is_rate_limited_so_delete_and_repost_cannot_bump_an_ad()
    {
        TestUser seller = await factory.CreateUserAsync();

        for (int i = 0; i < 2; i++)
        {
            AdDto ad = await seller.Client.CreateAdAsync();
            (await seller.Client.DeleteAsync($"/api/ads/{ad.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        Guid image = await seller.Client.UploadImageAsync();
        var third = await seller.Client.PostAsJsonAsync("/api/ads", TestData.NewAd(image));

        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }
}

public sealed class SpamLimitFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings)
    {
        settings["RateLimits:ContactRevealsPerHour"] = "3";
        settings["Chat:NewConversationsPerDay"] = "2";
    }
}

public sealed class SpamLimitTests(SpamLimitFactory factory) : IClassFixture<SpamLimitFactory>
{
    // A bot account must not be able to collect every seller's phone number.
    [Fact]
    public async Task Revealing_contact_details_is_rate_limited()
    {
        TestUser harvester = await factory.CreateUserAsync();
        var statuses = new List<HttpStatusCode>();

        for (int i = 0; i < 5; i++)
        {
            TestUser seller = await factory.CreateUserAsync(phone: $"088800000{i}", showPhone: true);
            statuses.Add((await harvester.Client.GetAsync($"/api/users/{seller.UserName}/contact")).StatusCode);
        }

        statuses.Take(3).ShouldAllBe(s => s == HttpStatusCode.OK);
        statuses.Skip(3).ShouldAllBe(s => s == HttpStatusCode.TooManyRequests);
    }

    // Owners cannot write first, but a buyer account could still write "great deal at <scam>" to
    // every seller. New conversations per day are limited; existing conversations are not affected.
    [Fact]
    public async Task Starting_new_conversations_is_limited_per_day_but_replies_are_not()
    {
        TestUser spammer = await factory.CreateUserAsync();
        var sellers = new List<(TestUser Seller, AdDto Ad)>();

        for (int i = 0; i < 3; i++)
        {
            TestUser seller = await factory.CreateUserAsync();
            sellers.Add((seller, await seller.Client.CreateAdAsync()));
        }

        Task<HttpResponseMessage> SendAsync(int i, string body) =>
            spammer.Client.PostAsJsonAsync($"/api/chat/threads/{sellers[i].Ad.Id}/{sellers[i].Seller.UserName}/messages", new { body });

        (await SendAsync(0, "Hi")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendAsync(1, "Hi")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var third = await SendAsync(2, "Hi");
        var followUp = await SendAsync(0, "Still available?");

        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await third.ProblemCodeAsync()).ShouldBe("too_many_new_conversations");
        followUp.StatusCode.ShouldBe(HttpStatusCode.OK);

        // A day later the limit is free again. (Each test class has its own API, so moving its clock is safe.)
        factory.Time.Advance(TimeSpan.FromHours(25));
        (await SendAsync(2, "Hi again")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

public sealed class ClientKeyTests
{
    // One home or phone connection usually gets a whole IPv6 /64 block. Counting each address
    // separately would let one client rotate through billions of addresses to dodge every limit.
    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff:ffff:ffff:ffff", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("203.0.113.7", "203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7", true)]
    public void Clients_are_grouped_by_ipv4_address_or_ipv6_64_block(string a, string b, bool same)
    {
        string keyA = RateLimits.ClientKey(IPAddress.Parse(a));
        string keyB = RateLimits.ClientKey(IPAddress.Parse(b));

        (keyA == keyB).ShouldBe(same);
    }
}

public sealed class ParallelSpamTests(SpamLimitFactory factory) : IClassFixture<SpamLimitFactory>
{
    // Six first messages sent at the same moment must not slip past the daily limit of two.
    [Fact]
    public async Task The_new_conversation_limit_holds_for_parallel_first_messages()
    {
        TestUser spammer = await factory.CreateUserAsync();
        var ads = new List<(string Seller, int AdId)>();

        for (int i = 0; i < 6; i++)
        {
            TestUser seller = await factory.CreateUserAsync();
            ads.Add((seller.UserName, (await seller.Client.CreateAdAsync()).Id));
        }

        var responses = await Task.WhenAll(ads.Select(a =>
            spammer.Client.PostAsJsonAsync($"/api/chat/threads/{a.AdId}/{a.Seller}/messages", new { body = "Great deal at my shop" })));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(2);
    }
}
