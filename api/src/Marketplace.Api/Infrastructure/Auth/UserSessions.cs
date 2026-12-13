using Marketplace.Api.Domain;
using Marketplace.Api.Features.Chat;
using Microsoft.AspNetCore.Identity;

namespace Marketplace.Api.Infrastructure.Auth;

// Ends every session of a user at once: a new security stamp invalidates all cookies, access tokens
// and refresh tokens (see SessionValidationMiddleware), and open chat connections are closed.
// Used for bans, role changes, account deletion and "log out everywhere".
public sealed class UserSessions(UserManager<AppUser> users, ChatConnections connections)
{
    public async Task EndAllAsync(AppUser user)
    {
        await users.UpdateSecurityStampAsync(user);
        connections.CloseAll(user.Id);
    }

    // For changes that already gave the user a new security stamp (a password change):
    // only the chat connections are left to close. The current browser tab reconnects with its renewed cookie.
    public void CloseConnections(string userId) => connections.CloseAll(userId);
}
