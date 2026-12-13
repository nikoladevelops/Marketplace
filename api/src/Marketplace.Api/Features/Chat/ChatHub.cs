using Marketplace.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Marketplace.Api.Features.Chat;

// Real-time channel at /hubs/chat. The server pushes MessageReceived / MessagesRead / AccountSuspended.
// Messages are sent through the REST endpoint only, so every message goes through the same
// validation and rate limit. SignalR's Clients.User(id) reaches every open connection (tab, phone) of that user.
[Authorize]
public sealed class ChatHub(ChatService chat) : Hub<IChatHubClient>
{
    // Called by an open chat window when a new message arrives, so it is marked as read right away.
    public async Task MarkThreadRead(int adId, string partnerUserName)
    {
        var (thread, _) = await chat.ResolveAsync(Context.User!.GetUserId(), adId, partnerUserName, Context.ConnectionAborted);

        if (thread is not null)
        {
            await chat.MarkReadAsync(thread, Context.ConnectionAborted);
        }
    }
}
