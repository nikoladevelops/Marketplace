using Marketplace.Api.Domain;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Features.Chat;

// All chat rules live here, shared by the REST endpoints and the SignalR hub:
//   - a thread is (ad, me, partner) and one of the two must own the ad
//   - nobody can message themselves
//   - the ad's owner can only reply: the other person has to write first (no cold messages to strangers)
//   - a block in either direction stops messages, except from admins
//   - banned users cannot receive new messages
//   - one user can start at most Chat:NewConversationsPerDay new conversations a day (spam)
public sealed class ChatLimits
{
    public int NewConversationsPerDay { get; set; } = 20;
}

public sealed class ChatService(
    AppDbContext db, IFileStorage storage, IHubContext<ChatHub, IChatHubClient> hub, IOptions<ChatLimits> options, TimeProvider time)
{
    public const int PageSize = 50;

    public sealed record Participant(string Id, string UserName, string? AvatarKey, bool IsAdmin, AccountStatus Status);

    public sealed record ThreadContext(Ad Ad, string? AdImageKey, string AdOwnerUserName, Participant Me, Participant Partner);

    public enum ThreadError { None, AdNotFound, PartnerNotFound, NotAParticipant, Self }

    public async Task<(ThreadContext? Thread, ThreadError Error)> ResolveAsync(string meId, int adId, string partnerUserName, CancellationToken ct)
    {
        var ad = await db.Ads.AsNoTracking()
            .Where(a => a.Id == adId)
            .Select(a => new
            {
                Ad = a,
                ImageKey = a.Images.OrderBy(i => i.SortOrder).Select(i => i.StorageKey).FirstOrDefault(),
                OwnerUserName = a.Owner.UserName!,
                OwnerSuspended = a.Owner.Status == AccountStatus.Banned,
            })
            .FirstOrDefaultAsync(ct);

        if (ad is null)
        {
            return (null, ThreadError.AdNotFound);
        }

        string normalized = partnerUserName.ToUpperInvariant();
        var admins = db.UserIdsInRole(Roles.Admin);
        var people = await db.Users.AsNoTracking()
            .Where(u => u.Id == meId || u.NormalizedUserName == normalized)
            .Select(u => new Participant(u.Id, u.UserName!, u.AvatarKey,
                admins.Contains(u.Id),
                u.Status))
            .ToListAsync(ct);

        Participant? me = people.FirstOrDefault(p => p.Id == meId);
        Participant? partner = people.FirstOrDefault(p => p.UserName.ToUpperInvariant() == normalized);

        if (me is null || partner is null)
        {
            return (null, ThreadError.PartnerNotFound);
        }

        if (partner.Id == me.Id)
        {
            return (null, ThreadError.Self);
        }

        if (ad.Ad.OwnerId != me.Id && ad.Ad.OwnerId != partner.Id)
        {
            return (null, ThreadError.NotAParticipant);
        }

        var thread = new ThreadContext(ad.Ad, ad.ImageKey, ad.OwnerUserName, me, partner);

        // The ad of a suspended seller is hidden from everyone else. A chat that already exists stays
        // readable (it is in both inboxes), but nobody can open a new one: that showed the hidden ad's
        // title, price and photo to anyone who typed its number into the address.
        if (ad.OwnerSuspended && ad.Ad.OwnerId != me.Id && !me.IsAdmin && !await ThreadExistsAsync(thread, ct))
        {
            return (null, ThreadError.AdNotFound);
        }

        return (thread, ThreadError.None);
    }

    public static IResult ToProblem(ThreadError error) => error switch
    {
        ThreadError.AdNotFound => Problems.NotFound("This ad does not exist."),
        ThreadError.PartnerNotFound => Problems.NotFound("No such user."),
        ThreadError.Self => Problems.Validation("partner", "You cannot message yourself."),
        _ => Problems.Forbidden("not_a_participant", "Chats are only possible between an ad's owner and an interested buyer."),
    };

    public async Task<(bool BlockedByMe, bool HasBlockedMe)> GetBlocksAsync(string meId, string partnerId, CancellationToken ct)
    {
        var blocks = await db.UserBlocks.AsNoTracking()
            .Where(b => (b.BlockerId == meId && b.BlockedId == partnerId) || (b.BlockerId == partnerId && b.BlockedId == meId))
            .Select(b => b.BlockerId)
            .ToListAsync(ct);

        return (blocks.Contains(meId), blocks.Contains(partnerId));
    }

    // Null means "you may send"; otherwise the reason, ready to show to the user.
    public async Task<string?> CanSendAsync(ThreadContext thread, CancellationToken ct)
    {
        if (thread.Partner.Status == AccountStatus.Banned)
        {
            return "This user is no longer available.";
        }

        if (thread.Ad.OwnerId == thread.Me.Id && !await PartnerHasWrittenAsync(thread, ct))
        {
            return "You can reply once this person has written to you about your ad.";
        }

        if (thread.Me.IsAdmin)
        {
            return null;
        }

        var (blockedByMe, hasBlockedMe) = await GetBlocksAsync(thread.Me.Id, thread.Partner.Id, ct);

        return blockedByMe ? "You blocked this user. Unblock them to send messages."
            : hasBlockedMe ? "You cannot send messages to this user."
            : null;
    }

    public Task<bool> PartnerHasWrittenAsync(ThreadContext thread, CancellationToken ct) =>
        db.ChatMessages.AnyAsync(m => m.AdId == thread.Ad.Id && m.SenderId == thread.Partner.Id && m.ReceiverId == thread.Me.Id, ct);

    public async Task<(ChatMessageResponse? Message, IResult? Error)> SendAsync(string meId, int adId, string partnerUserName, string body, CancellationToken ct)
    {
        body = TextRules.Clean(body);

        if (body.Length is 0 or > ChatMessage.BodyMax)
        {
            return (null, Problems.Validation("body", $"Messages must be 1 to {ChatMessage.BodyMax} characters."));
        }

        var (thread, error) = await ResolveAsync(meId, adId, partnerUserName, ct);

        if (thread is null)
        {
            return (null, ToProblem(error));
        }

        if (await CanSendAsync(thread, ct) is { } reason)
        {
            return (null, Problems.Forbidden("cannot_send", reason));
        }

        DateTime now = time.GetUtcNow().UtcDateTime;

        // The lock makes parallel first messages wait for each other, so they cannot all pass the daily limit.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        if (!thread.Me.IsAdmin)
        {
            await db.LockUserAsync(meId, ct);

            if (!await ThreadExistsAsync(thread, ct)
                && await CountConversationsStartedAsync(meId, since: now.AddDays(-1), ct) >= options.Value.NewConversationsPerDay)
            {
                return (null, Problems.TooManyRequests("too_many_new_conversations",
                    "You have started many new conversations today. Please try again tomorrow."));
            }
        }

        var message = new ChatMessage { AdId = adId, SenderId = meId, ReceiverId = thread.Partner.Id, Body = body, SentAtUtc = now };
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var response = new ChatMessageResponse(message.Id, adId, thread.Me.UserName, thread.Partner.UserName, body, message.SentAtUtc, null);

        // Both sides get the event: the receiver to show it, the sender's other tabs/devices to stay in sync.
        await hub.Clients.Users(meId, thread.Partner.Id).MessageReceived(response);

        return (response, null);
    }

    private Task<bool> ThreadExistsAsync(ThreadContext thread, CancellationToken ct) =>
        db.ChatMessages.AnyAsync(m => m.AdId == thread.Ad.Id
            && ((m.SenderId == thread.Me.Id && m.ReceiverId == thread.Partner.Id) || (m.SenderId == thread.Partner.Id && m.ReceiverId == thread.Me.Id)), ct);

    // Counts the user's messages since the given time that were the first message of their thread.
    private Task<int> CountConversationsStartedAsync(string userId, DateTime since, CancellationToken ct) =>
        db.ChatMessages.CountAsync(m => m.SenderId == userId && m.SentAtUtc >= since
            && !db.ChatMessages.Any(earlier => earlier.AdId == m.AdId && earlier.Id < m.Id
                && ((earlier.SenderId == m.SenderId && earlier.ReceiverId == m.ReceiverId)
                    || (earlier.SenderId == m.ReceiverId && earlier.ReceiverId == m.SenderId))), ct);

    public async Task MarkReadAsync(ThreadContext thread, CancellationToken ct)
    {
        DateTime now = time.GetUtcNow().UtcDateTime;

        int changed = await db.ChatMessages
            .Where(m => m.AdId == thread.Ad.Id && m.SenderId == thread.Partner.Id && m.ReceiverId == thread.Me.Id && m.ReadAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAtUtc, now), ct);

        if (changed > 0)
        {
            await hub.Clients.Users(thread.Me.Id, thread.Partner.Id).MessagesRead(new MessagesReadEvent(thread.Ad.Id, thread.Me.UserName, now));
        }
    }

    // Messages are paged backwards: newest first, then "load older" with beforeId.
    public async Task<(List<ChatMessageResponse> Messages, bool HasOlder)> GetMessagesAsync(
        int adId, string userA, string userB, long? beforeId, int take, CancellationToken ct)
    {
        var page = await db.ChatMessages.AsNoTracking()
            .Where(m => m.AdId == adId
                        && ((m.SenderId == userA && m.ReceiverId == userB) || (m.SenderId == userB && m.ReceiverId == userA))
                        && (beforeId == null || m.Id < beforeId))
            .OrderByDescending(m => m.Id)
            .Take(take + 1)
            .Select(m => new ChatMessageResponse(m.Id, m.AdId, m.Sender.UserName!, m.Receiver.UserName!, m.Body, m.SentAtUtc, m.ReadAtUtc))
            .ToListAsync(ct);

        bool hasOlder = page.Count > take;

        return (page.Take(take).Reverse().ToList(), hasOlder);
    }

    // The inbox is computed in SQL: one row per (ad, partner) with the last message id and unread count.
    public async Task<PagedResult<ConversationResponse>> GetConversationsAsync(string meId, int page, int pageSize, CancellationToken ct)
    {
        var groups = db.ChatMessages.AsNoTracking()
            .Where(m => m.SenderId == meId || m.ReceiverId == meId)
            .GroupBy(m => new { m.AdId, PartnerId = m.SenderId == meId ? m.ReceiverId : m.SenderId })
            .Select(g => new
            {
                g.Key.AdId,
                g.Key.PartnerId,
                LastId = g.Max(m => m.Id),
                Unread = g.Count(m => m.ReceiverId == meId && m.ReadAtUtc == null),
            });

        int total = await groups.CountAsync(ct);

        var rows = await groups.OrderByDescending(g => g.LastId).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var lastIds = rows.Select(r => r.LastId).ToList();
        var lastMessages = await db.ChatMessages.AsNoTracking()
            .Where(m => lastIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Body, m.SentAtUtc, m.SenderId })
            .ToDictionaryAsync(m => m.Id, ct);

        var adIds = rows.Select(r => r.AdId).Distinct().ToList();
        var ads = await db.Ads.AsNoTracking()
            .Where(a => adIds.Contains(a.Id))
            .Select(a => new { a.Id, a.Title, ImageKey = a.Images.OrderBy(i => i.SortOrder).Select(i => i.StorageKey).FirstOrDefault() })
            .ToDictionaryAsync(a => a.Id, ct);

        var partnerIds = rows.Select(r => r.PartnerId).Distinct().ToList();
        var partners = await db.Users.AsNoTracking()
            .Where(u => partnerIds.Contains(u.Id))
            .Select(u => new { u.Id, u.UserName, AvatarKey = u.Status == AccountStatus.Banned ? null : u.AvatarKey })
            .ToDictionaryAsync(u => u.Id, ct);

        // An ad or account deleted between these queries is skipped instead of failing the whole inbox.
        var items = rows
            .Where(r => lastMessages.ContainsKey(r.LastId) && ads.ContainsKey(r.AdId) && partners.ContainsKey(r.PartnerId))
            .Select(r =>
            {
                var last = lastMessages[r.LastId];
                var ad = ads[r.AdId];
                var partner = partners[r.PartnerId];

                return new ConversationResponse(
                    r.AdId, ad.Title, Url(ad.ImageKey), partner.UserName!, Url(partner.AvatarKey),
                    last.Body, last.SenderId == meId, last.SentAtUtc, r.Unread);
            })
            .ToList();

        return new PagedResult<ConversationResponse>(items, page, pageSize, total);
    }

    public Task<int> GetUnreadCountAsync(string meId, CancellationToken ct) =>
        db.ChatMessages.CountAsync(m => m.ReceiverId == meId && m.ReadAtUtc == null, ct);

    public string? Url(string? key) => key is null ? null : storage.GetUrl(key);
}
