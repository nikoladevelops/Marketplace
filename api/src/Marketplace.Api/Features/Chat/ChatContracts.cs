using System.ComponentModel.DataAnnotations;
using Marketplace.Api.Domain;

namespace Marketplace.Api.Features.Chat;

public sealed record ChatMessageResponse(
    long Id,
    int AdId,
    string SenderUserName,
    string ReceiverUserName,
    string Body,
    DateTime SentAtUtc,
    DateTime? ReadAtUtc);

public sealed record ConversationResponse(
    int AdId,
    string AdTitle,
    string? AdImageUrl,
    string PartnerUserName,
    string? PartnerAvatarUrl,
    string LastMessage,
    bool LastMessageIsMine,
    DateTime LastSentAtUtc,
    int UnreadCount);

public sealed record ThreadAdResponse(int Id, string Title, decimal Price, string? ImageUrl, string OwnerUserName);

public sealed record ThreadPartnerResponse(string UserName, string? AvatarUrl, bool IsAdmin, bool IsBanned);

public sealed record ThreadResponse(
    ThreadAdResponse Ad,
    ThreadPartnerResponse Partner,
    IReadOnlyList<ChatMessageResponse> Messages,
    bool HasOlder,
    bool IsBlockedByMe,
    bool HasBlockedMe,
    bool CanSend,
    string? CannotSendReason,
    bool AlreadyReported,
    bool CanReport,
    bool CanSharePhone);

public sealed record SendMessageRequest([property: Required, StringLength(ChatMessage.BodyMax, MinimumLength = 1)] string Body);

public sealed record ReportThreadRequest(
    ReportReason Reason,
    [property: Required, StringLength(ChatReport.DescriptionMax, MinimumLength = ChatReport.DescriptionMin)] string Description);

public sealed record MessagesReadEvent(int AdId, string ReaderUserName, DateTime ReadAtUtc);

public sealed record UnreadCountResponse(int Count);

// Events the server pushes to connected clients over SignalR.
public interface IChatHubClient
{
    Task MessageReceived(ChatMessageResponse message);
    Task MessagesRead(MessagesReadEvent e);
    Task AccountSuspended();
}
