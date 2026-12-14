using Marketplace.Api.Domain;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Chat;

public static class ChatEndpoints
{
    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var chat = app.MapGroup("/api/chat").WithTags("Chat").RequireAuthorization();

        chat.MapGet("/conversations", async (int? page, int? pageSize, HttpContext http, ChatService service, CancellationToken ct) =>
        {
            var (p, size) = Paging.Normalize(page, pageSize, 20, 50);
            return TypedResults.Ok(await service.GetConversationsAsync(http.User.GetUserId(), p, size, ct));
        }).WithName("GetConversations");

        chat.MapGet("/unread-count", async (HttpContext http, ChatService service, CancellationToken ct) =>
            TypedResults.Ok(new UnreadCountResponse(await service.GetUnreadCountAsync(http.User.GetUserId(), ct))))
            .WithName("GetUnreadCount");

        var thread = chat.MapGroup("/threads/{adId:int}/{partnerUserName}");
        thread.MapGet("/", GetThreadAsync).WithName("GetThread").Produces<ThreadResponse>().ProducesProblem(403).ProducesProblem(404).RequireRateLimiting(RateLimits.ChatActions);
        thread.MapPost("/messages", SendAsync).WithName("SendMessage").Produces<ChatMessageResponse>().ProducesValidationProblem().ProducesProblem(403).RequireRateLimiting(RateLimits.Messages);
        thread.MapPost("/read", MarkReadAsync).WithName("MarkThreadRead").Produces(204).RequireRateLimiting(RateLimits.ChatActions);
        thread.MapPost("/share-phone", SharePhoneAsync).WithName("SharePhone").Produces<ChatMessageResponse>().ProducesValidationProblem().ProducesProblem(403).RequireRateLimiting(RateLimits.Messages);
        thread.MapPost("/report", ReportAsync).WithName("ReportThread").Produces(201).ProducesValidationProblem().ProducesProblem(403).ProducesProblem(409).RequireRateLimiting(RateLimits.ChatActions);

        var blocks = app.MapGroup("/api/users/{userName}/block").WithTags("Chat").RequireAuthorization().RequireRateLimiting(RateLimits.ChatActions);
        blocks.MapPut("/", BlockAsync).WithName("BlockUser").Produces(204).ProducesProblem(403).ProducesProblem(404);
        blocks.MapDelete("/", UnblockAsync).WithName("UnblockUser").Produces(204).ProducesProblem(404);
    }

    // Opening a thread also marks the partner's messages as read.
    private static async Task<IResult> GetThreadAsync(
        int adId, string partnerUserName, long? beforeId, HttpContext http, ChatService chat, AppDbContext db, CancellationToken ct)
    {
        string meId = http.User.GetUserId();
        var (thread, error) = await chat.ResolveAsync(meId, adId, partnerUserName, ct);

        if (thread is null)
        {
            return ChatService.ToProblem(error);
        }

        var (messages, hasOlder) = await chat.GetMessagesAsync(adId, meId, thread.Partner.Id, beforeId, ChatService.PageSize, ct);

        if (beforeId is null)
        {
            await chat.MarkReadAsync(thread, ct);
        }

        var (blockedByMe, hasBlockedMe) = await chat.GetBlocksAsync(meId, thread.Partner.Id, ct);
        string? cannotSendReason = await chat.CanSendAsync(thread, ct) is { } reason ? http.Translate(reason) : null;
        bool canSend = cannotSendReason is null;
        bool reported = await db.ChatReports.AnyAsync(r => r.ReporterId == meId && r.AdId == adId && r.ReportedUserId == thread.Partner.Id, ct);
        bool canReport = !reported && !thread.Partner.IsAdmin && await chat.PartnerHasWrittenAsync(thread, ct);
        string? myPhone = await db.Users.Where(u => u.Id == meId).Select(u => u.PhoneNumber).FirstAsync(ct);

        return TypedResults.Ok(new ThreadResponse(
            new ThreadAdResponse(thread.Ad.Id, thread.Ad.Title, thread.Ad.Price, chat.Url(thread.AdImageKey), thread.AdOwnerUserName),
            new ThreadPartnerResponse(
                thread.Partner.UserName,
                // A suspended account's picture is hidden like the rest of its profile (often it is why it was suspended).
                thread.Partner.Status == AccountStatus.Banned ? null : chat.Url(thread.Partner.AvatarKey),
                thread.Partner.IsAdmin,
                thread.Partner.Status == AccountStatus.Banned),
            messages,
            hasOlder,
            blockedByMe,
            hasBlockedMe,
            canSend,
            cannotSendReason,
            reported,
            canReport,
            CanSharePhone: canSend && PhoneNumbers.IsValid(myPhone)));
    }

    private static async Task<IResult> SendAsync(
        int adId, string partnerUserName, SendMessageRequest request, HttpContext http, ChatService chat, CancellationToken ct)
    {
        var (message, error) = await chat.SendAsync(http.User.GetUserId(), adId, partnerUserName, request.Body, ct);

        return message is null ? error! : TypedResults.Ok(message);
    }

    private static async Task<IResult> MarkReadAsync(int adId, string partnerUserName, HttpContext http, ChatService chat, CancellationToken ct)
    {
        var (thread, error) = await chat.ResolveAsync(http.User.GetUserId(), adId, partnerUserName, ct);

        if (thread is null)
        {
            return ChatService.ToProblem(error);
        }

        await chat.MarkReadAsync(thread, ct);

        return TypedResults.NoContent();
    }

    // One click to send your own (validated) phone number as a message.
    private static async Task<IResult> SharePhoneAsync(int adId, string partnerUserName, HttpContext http, ChatService chat, AppDbContext db, CancellationToken ct)
    {
        string meId = http.User.GetUserId();
        string? phone = await db.Users.Where(u => u.Id == meId).Select(u => u.PhoneNumber).FirstAsync(ct);

        if (!PhoneNumbers.IsValid(phone))
        {
            return Problems.Validation("phoneNumber", "Add a valid phone number to your profile first.");
        }

        var (message, error) = await chat.SendAsync(meId, adId, partnerUserName, http.Translate($"📞 My phone number: {phone}"), ct);

        return message is null ? error! : TypedResults.Ok(message);
    }

    private static async Task<IResult> ReportAsync(
        int adId, string partnerUserName, ReportThreadRequest request, HttpContext http, ChatService chat, AppDbContext db, CancellationToken ct)
    {
        string meId = http.User.GetUserId();
        var (thread, error) = await chat.ResolveAsync(meId, adId, partnerUserName, ct);

        if (thread is null)
        {
            return ChatService.ToProblem(error);
        }

        if (thread.Partner.IsAdmin)
        {
            return Problems.Forbidden("admin_target", "Administrators cannot be reported.");
        }

        if (!Enum.IsDefined(request.Reason))
        {
            return Problems.Validation("reason", "Pick a valid reason.");
        }

        string description = TextRules.Clean(request.Description);

        if (TextRules.VisibleLength(description) < ChatReport.DescriptionMin)
        {
            return Problems.Validation("description", $"Describe what happened in at least {ChatReport.DescriptionMin} characters.");
        }

        if (description.Length > ChatReport.DescriptionMax)
        {
            return Problems.Validation("description", TextRules.TooLong(ChatReport.DescriptionMax));
        }

        // Only a chat the other person actually wrote in can be reported, so admins never get empty reports.
        if (!await chat.PartnerHasWrittenAsync(thread, ct))
        {
            return Problems.Validation("partner", "There is nothing to report: this person has not written to you.");
        }

        db.ChatReports.Add(new ChatReport
        {
            ReporterId = meId,
            ReportedUserId = thread.Partner.Id,
            AdId = adId,
            Reason = request.Reason,
            Description = description,
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (AppDbContext.IsUniqueViolation(ex))
        {
            // The unique index (reporter, ad, reported user) rejected a second report.
            return Problems.Conflict("already_reported", "You already reported this chat.");
        }

        return TypedResults.Created();
    }

    private static async Task<IResult> BlockAsync(string userName, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        string meId = http.User.GetUserId();
        var target = await FindUserAsync(userName, db, ct);

        if (target is null)
        {
            return Problems.NotFound("No such user.");
        }

        if (target.Id == meId)
        {
            return Problems.Validation("userName", "You cannot block yourself.");
        }

        if (target.IsAdmin)
        {
            return Problems.Forbidden("admin_target", "Administrators cannot be blocked.");
        }

        if (!await db.UserBlocks.AnyAsync(b => b.BlockerId == meId && b.BlockedId == target.Id, ct))
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = meId, BlockedId = target.Id });

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (AppDbContext.IsUniqueViolation(ex))
            {
                // A parallel request created the same block; blocking is idempotent.
            }
        }

        // What they wrote before the block counts as seen: it must not keep the unread badge lit for ever.
        // (The chat itself stays readable, e.g. as evidence for a report.)
        await db.ChatMessages
            .Where(m => m.SenderId == target.Id && m.ReceiverId == meId && m.ReadAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ReadAtUtc, DateTime.UtcNow), ct);

        return TypedResults.NoContent();
    }

    private static async Task<IResult> UnblockAsync(string userName, HttpContext http, AppDbContext db, CancellationToken ct)
    {
        string meId = http.User.GetUserId();
        var target = await FindUserAsync(userName, db, ct);

        if (target is null)
        {
            return Problems.NotFound("No such user.");
        }

        await db.UserBlocks.Where(b => b.BlockerId == meId && b.BlockedId == target.Id).ExecuteDeleteAsync(ct);

        return TypedResults.NoContent();
    }

    private sealed record UserRef(string Id, bool IsAdmin);

    private static Task<UserRef?> FindUserAsync(string userName, AppDbContext db, CancellationToken ct)
    {
        var admins = db.UserIdsInRole(Roles.Admin);

        return db.Users.AsNoTracking()
            .Where(u => u.NormalizedUserName == userName.ToUpperInvariant())
            .Select(u => new UserRef(u.Id, admins.Contains(u.Id)))
            .FirstOrDefaultAsync(ct);
    }
}
