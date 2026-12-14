using Marketplace.Api.Domain;
using Marketplace.Api.Features.Chat;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace Marketplace.Api.Infrastructure.Auth;

// Ends every session of a user at once: a new security stamp invalidates all cookies, access tokens
// and refresh tokens (see SessionValidationMiddleware), and open chat connections are closed.
// Used for bans, role changes, account deletion and "log out everywhere".
// It also forgets the cached session check, so the next request sees the change.
public sealed class UserSessions(UserManager<AppUser> users, ChatConnections connections, IMemoryCache cache)
{
    public async Task EndAllAsync(AppUser user)
    {
        await users.UpdateSecurityStampAsync(user);
        CloseConnections(user.Id);
    }

    // For changes that already gave the user a new security stamp or removed the account: only the
    // chat connections and the cached check are left.
    public void CloseConnections(string userId)
    {
        ForgetCachedCheck(userId);
        connections.CloseAll(userId);
    }

    // A password change keeps the current browser signed in with a renewed cookie. Its chat connection
    // is closed only after that response was sent: closing it first made the tab ask "who am I?" with
    // the old cookie before the new one arrived, and it looked signed out.
    public void CloseConnectionsAfterResponse(HttpContext http, string userId)
    {
        ForgetCachedCheck(userId);
        http.Response.OnCompleted(() =>
        {
            connections.CloseAll(userId);
            return Task.CompletedTask;
        });
    }

    private void ForgetCachedCheck(string userId) => cache.Remove(SessionValidationMiddleware.CacheKey(userId));
}
