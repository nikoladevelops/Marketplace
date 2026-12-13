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

    // For changes that already gave the user a new security stamp (a password change) or removed
    // the account: only the chat connections and the cached check are left. The current browser tab
    // reconnects with its renewed cookie.
    public void CloseConnections(string userId)
    {
        cache.Remove(SessionValidationMiddleware.CacheKey(userId));
        connections.CloseAll(userId);
    }
}
