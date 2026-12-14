using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Infrastructure.Auth;

// Removes an account with everything it owns. Used by admins and by users deleting themselves.
// Ads, images, messages, reports, blocks and ban history go with the user (ON DELETE CASCADE);
// the files on disk are deleted here, after the database agreed.
public sealed class AccountDeletion(UserManager<AppUser> users, AppDbContext db, UserSessions sessions, IFileStorage storage)
{
    // null when it worked, otherwise Identity's error text.
    public async Task<string?> DeleteAsync(AppUser user, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Uploads take the same lock, so no new file can appear between listing the files and deleting the rows.
        await db.LockUserAsync(user.Id, ct);

        var fileKeys = await db.AdImages.Where(i => i.OwnerId == user.Id).Select(i => i.StorageKey).ToListAsync(ct);
        string? avatar = await db.Users.Where(u => u.Id == user.Id).Select(u => u.AvatarKey).FirstOrDefaultAsync(ct);

        if (avatar is not null)
        {
            fileKeys.Add(avatar);
        }

        IdentityResult result = await users.DeleteAsync(user);

        if (!result.Succeeded)
        {
            return string.Join(" ", result.Errors.Select(e => e.Description));
        }

        await transaction.CommitAsync(ct);
        sessions.CloseConnections(user.Id);

        foreach (string key in fileKeys)
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }

        return null;
    }
}
