using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Marketplace.Api.Features.Chat;

// Real-time channel at /hubs/chat. It only pushes events to clients (MessageReceived, MessagesRead,
// AccountSuspended); it has no methods clients can call. Everything a client does goes through the
// REST endpoints, so validation and rate limits always apply.
//
// The connection request itself passes SessionValidationMiddleware, so only valid sessions connect.
// SignalR's Clients.User(id) reaches every open connection (tab, phone) of that user.
[Authorize]
public sealed class ChatHub(ChatConnections connections) : Hub<IChatHubClient>
{
    public override Task OnConnectedAsync()
    {
        if (!connections.TryAdd(Context.UserIdentifier!, Context))
        {
            Context.Abort();
        }

        return Task.CompletedTask;
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.UserIdentifier!, Context.ConnectionId);
        return Task.CompletedTask;
    }
}
