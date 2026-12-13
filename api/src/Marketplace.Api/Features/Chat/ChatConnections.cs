using Microsoft.AspNetCore.SignalR;

namespace Marketplace.Api.Features.Chat;

// The open chat connections of each user, so the server can
//   - close them all when the user's sessions end (ban, password change, "log out everywhere"),
//     otherwise a stolen session would keep receiving messages over its open WebSocket
//   - refuse more than MaxPerUser at once (every connection costs memory)
// Kept in memory, which is right for one API instance. Several instances behind a load balancer
// would need a SignalR backplane (e.g. Redis) and a shared registry.
public sealed class ChatConnections
{
    public const int MaxPerUser = 10;

    private readonly Dictionary<string, Dictionary<string, HubCallerContext>> _byUser = [];
    private readonly Lock _lock = new();

    // Returns false when the user already has MaxPerUser connections.
    public bool TryAdd(string userId, HubCallerContext connection)
    {
        lock (_lock)
        {
            if (!_byUser.TryGetValue(userId, out var connections))
            {
                _byUser[userId] = connections = [];
            }

            if (connections.Count >= MaxPerUser)
            {
                return false;
            }

            connections[connection.ConnectionId] = connection;
            return true;
        }
    }

    public void Remove(string userId, string connectionId)
    {
        lock (_lock)
        {
            if (_byUser.TryGetValue(userId, out var connections) && connections.Remove(connectionId) && connections.Count == 0)
            {
                _byUser.Remove(userId);
            }
        }
    }

    public void CloseAll(string userId)
    {
        List<HubCallerContext> toClose;

        lock (_lock)
        {
            if (!_byUser.Remove(userId, out var connections))
            {
                return;
            }

            toClose = [.. connections.Values];
        }

        // Outside the lock: Abort triggers OnDisconnectedAsync, which calls Remove.
        foreach (var connection in toClose)
        {
            connection.Abort();
        }
    }
}
