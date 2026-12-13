using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Marketplace.Api.IntegrationTests;

public sealed record MessageDto(long Id, int AdId, string SenderUserName, string ReceiverUserName, string Body, DateTime SentAtUtc, DateTime? ReadAtUtc);

public sealed record ConversationDto(int AdId, string AdTitle, string PartnerUserName, string LastMessage, int UnreadCount);

public sealed record ThreadDto(List<MessageDto> Messages, bool HasOlder, bool IsBlockedByMe, bool HasBlockedMe, bool CanSend, string? CannotSendReason, bool AlreadyReported, bool CanReport);

public sealed class ChatTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string ThreadUrl(int adId, string partner) => $"/api/chat/threads/{adId}/{partner}";

    private static Task<HttpResponseMessage> SendAsync(TestUser from, int adId, string to, string body) =>
        from.Client.PostAsJsonAsync(ThreadUrl(adId, to) + "/messages", new { body });

    [Fact]
    public async Task Buyer_and_seller_exchange_messages_and_the_inbox_counts_unread()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        (await SendAsync(buyer, ad.Id, seller.UserName, "Is it still available?")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendAsync(buyer, ad.Id, seller.UserName, "I can pick it up today.")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var inbox = await (await seller.Client.GetAsync("/api/chat/conversations")).ReadAsync<PagedDto<ConversationDto>>();
        inbox.Items.Single().ShouldSatisfyAllConditions(
            c => c.PartnerUserName.ShouldBe(buyer.UserName),
            c => c.UnreadCount.ShouldBe(2),
            c => c.LastMessage.ShouldBe("I can pick it up today."));

        // Opening the thread marks the messages as read.
        var thread = await (await seller.Client.GetAsync(ThreadUrl(ad.Id, buyer.UserName))).ReadAsync<ThreadDto>();
        thread.Messages.Select(m => m.Body).ShouldBe(["Is it still available?", "I can pick it up today."]);
        (await (await seller.Client.GetAsync("/api/chat/unread-count")).ReadAsync<UnreadDto>()).Count.ShouldBe(0);
    }

    [Fact]
    public async Task Outsiders_cannot_start_or_read_a_chat_about_someone_elses_ad()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        TestUser outsider = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await SendAsync(buyer, ad.Id, seller.UserName, "Hello");

        // The outsider tries to message the buyer "about" the seller's ad, and to read the buyer's thread.
        var send = await SendAsync(outsider, ad.Id, buyer.UserName, "Hi there");
        var read = await outsider.Client.GetAsync(ThreadUrl(ad.Id, buyer.UserName));

        send.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_ad_owner_can_reply_but_cannot_cold_message_strangers()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        TestUser stranger = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        var coldMessage = await SendAsync(seller, ad.Id, stranger.UserName, "Want to buy my phone?");
        await SendAsync(buyer, ad.Id, seller.UserName, "Is the price negotiable?");
        var reply = await SendAsync(seller, ad.Id, buyer.UserName, "A little, make an offer.");

        coldMessage.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await coldMessage.ProblemCodeAsync()).ShouldBe("cannot_send");
        var strangerThread = await (await seller.Client.GetAsync(ThreadUrl(ad.Id, stranger.UserName))).ReadAsync<ThreadDto>();
        strangerThread.CanSend.ShouldBeFalse();
        strangerThread.CannotSendReason.ShouldNotBeNullOrEmpty();
        strangerThread.CanReport.ShouldBeFalse();
        reply.StatusCode.ShouldBe(HttpStatusCode.OK);

        var buyersView = await (await buyer.Client.GetAsync(ThreadUrl(ad.Id, seller.UserName))).ReadAsync<ThreadDto>();
        buyersView.Messages.Select(m => m.Body).ShouldBe(["Is the price negotiable?", "A little, make an offer."]);
        buyersView.CanSend.ShouldBeTrue();
    }

    [Fact]
    public async Task Nobody_can_message_a_banned_user()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await SendAsync(buyer, ad.Id, seller.UserName, "Hello");
        await BanAsync(buyer.Id);

        var response = await SendAsync(seller, ad.Id, buyer.UserName, "Are you there?");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.ProblemCodeAsync()).ShouldBe("cannot_send");
    }

    [Fact]
    public async Task Cannot_message_yourself()
    {
        TestUser seller = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        (await SendAsync(seller, ad.Id, seller.UserName, "Talking to myself")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_block_stops_messages_in_both_directions_but_not_from_admins()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await seller.Client.CreateAdAsync();
        await SendAsync(buyer, ad.Id, seller.UserName, "Hello");

        (await seller.Client.PutAsync($"/api/users/{buyer.UserName}/block", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var fromBuyer = await SendAsync(buyer, ad.Id, seller.UserName, "Why no answer?");
        var fromSeller = await SendAsync(seller, ad.Id, buyer.UserName, "Bye");
        var fromAdmin = await SendAsync(admin, ad.Id, seller.UserName, "Admin here");

        fromBuyer.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fromBuyer.ProblemCodeAsync()).ShouldBe("cannot_send");
        fromSeller.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        fromAdmin.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await seller.Client.DeleteAsync($"/api/users/{buyer.UserName}/block")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(buyer, ad.Id, seller.UserName, "Thanks for unblocking")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Admins_cannot_be_blocked_or_reported()
    {
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        TestUser user = await factory.CreateUserAsync();
        AdDto ad = await user.Client.CreateAdAsync();
        await SendAsync(admin, ad.Id, user.UserName, "Please update your listing.");

        var block = await user.Client.PutAsync($"/api/users/{admin.UserName}/block", null);
        var report = await user.Client.PostAsJsonAsync(ThreadUrl(ad.Id, admin.UserName) + "/report", new { reason = "Harassment", description = "Trying to report an admin here." });

        block.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        report.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_thread_can_be_reported_once()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        await SendAsync(buyer, ad.Id, seller.UserName, "Send me money first please");
        var body = new { reason = "Scam", description = "Asked for a prepayment by bank transfer." };

        var first = await seller.Client.PostAsJsonAsync(ThreadUrl(ad.Id, buyer.UserName) + "/report", body);
        var second = await seller.Client.PostAsJsonAsync(ThreadUrl(ad.Id, buyer.UserName) + "/report", body);
        var tooShort = await buyer.Client.PostAsJsonAsync(ThreadUrl(ad.Id, seller.UserName) + "/report", new { reason = "Spam", description = "bad" });

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        tooShort.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_chat_where_the_other_person_never_wrote_cannot_be_reported()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();

        var report = await buyer.Client.PostAsJsonAsync(ThreadUrl(ad.Id, seller.UserName) + "/report",
            new { reason = "Spam", description = "Reporting someone who never wrote to me." });

        report.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Messages_arrive_in_real_time_over_SignalR()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        var (_, sellerTokens) = await factory.CreateBearerClientAsync(seller.UserName);

        await using HubConnection connection = Connect(sellerTokens.AccessToken);
        var received = new TaskCompletionSource<MessageDto>();
        connection.On<MessageDto>("MessageReceived", m => received.TrySetResult(m));
        await connection.StartAsync();

        await SendAsync(buyer, ad.Id, seller.UserName, "Real-time hello");

        MessageDto message = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        message.Body.ShouldBe("Real-time hello");
        message.SenderUserName.ShouldBe(buyer.UserName);
    }

    // A WebSocket stays open for hours: ending the session must also end what it can do.
    [Theory]
    [InlineData("ban")]
    [InlineData("logout-everywhere")]
    public async Task An_ended_session_cannot_keep_using_an_open_hub_connection(string howTheSessionEnds)
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        var (buyerClient, buyerTokens) = await factory.CreateBearerClientAsync(buyer.UserName);

        await using HubConnection connection = Connect(buyerTokens.AccessToken);
        await connection.StartAsync();
        await connection.InvokeAsync("MarkThreadRead", ad.Id, seller.UserName); // works while the session is valid

        if (howTheSessionEnds == "ban")
        {
            await BanAsync(buyer.Id);
        }
        else
        {
            (await buyerClient.PostAsync("/api/auth/logout-everywhere", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await Should.ThrowAsync<Exception>(() => connection.InvokeAsync("MarkThreadRead", ad.Id, seller.UserName));
    }

    [Fact]
    public async Task Messages_can_only_be_sent_over_rest_so_the_rate_limit_always_applies()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync();
        AdDto ad = await seller.Client.CreateAdAsync();
        var (_, buyerTokens) = await factory.CreateBearerClientAsync(buyer.UserName);

        await using HubConnection connection = Connect(buyerTokens.AccessToken);
        await connection.StartAsync();

        await Should.ThrowAsync<Exception>(() => connection.InvokeAsync<MessageDto>("SendMessage", ad.Id, seller.UserName, "Spam"));
    }

    private Task BanAsync(string userId) =>
        factory.UseDbAsync(async db =>
        {
            var user = await db.Users.FindAsync(userId);
            user!.Status = AccountStatus.Banned;
            await db.SaveChangesAsync();
        });

    private HubConnection Connect(string accessToken) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/chat"), o =>
            {
                // A real WebSocket through the in-memory test server, like a browser: after connecting,
                // hub calls no longer pass through the HTTP middleware, only through the hub filter.
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                o.Transports = HttpTransportType.WebSockets;
                o.WebSocketFactory = async (context, ct) =>
                {
                    var socketClient = factory.Server.CreateWebSocketClient();
                    socketClient.ConfigureRequest = r => r.Headers.Authorization = $"Bearer {accessToken}";
                    return await socketClient.ConnectAsync(context.Uri, ct);
                };
            })
            .Build();

    private sealed record UnreadDto(int Count);
}

public sealed class LowMessageRateLimitFactory : ApiFactory
{
    protected override void AddSettings(IDictionary<string, string?> settings) => settings["RateLimits:MessagesPerMinute"] = "3";
}

public sealed class MessageRateLimitTests(LowMessageRateLimitFactory factory) : IClassFixture<LowMessageRateLimitFactory>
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
}
