using Marketplace.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Marketplace.Api.Features.Chat;

// Real-time channel at /hubs/chat. The server pushes MessageReceived / MessagesRead / AccountSuspended.
// Clients may also send through the hub; the rules are the same as the REST endpoints (ChatService).
// SignalR's Clients.User(id) reaches every open connection (tab, phone) of that user.
[Authorize]
public sealed class ChatHub(ChatService chat) : Hub<IChatHubClient>
{
    public async Task<ChatMessageResponse> SendMessage(int adId, string partnerUserName, string body)
    {
        var (message, error) = await chat.SendAsync(Context.User!.GetUserId(), adId, partnerUserName, body, Context.ConnectionAborted);

        return message ?? throw new HubException(DescribeError(error));
    }

    public async Task MarkThreadRead(int adId, string partnerUserName)
    {
        var (thread, _) = await chat.ResolveAsync(Context.User!.GetUserId(), adId, partnerUserName, Context.ConnectionAborted);

        if (thread is not null)
        {
            await chat.MarkReadAsync(thread, Context.ConnectionAborted);
        }
    }

    private static string DescribeError(IResult? error) =>
        error is Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult p ? p.ProblemDetails.Detail ?? "Message not sent."
        : error is Microsoft.AspNetCore.Http.HttpResults.ValidationProblem v ? string.Join(" ", v.ProblemDetails.Errors.SelectMany(e => e.Value))
        : "Message not sent.";
}
