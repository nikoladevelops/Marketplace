using Marketplace.Api.Domain;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Chat;

// A WebSocket stays open for hours, so the per-request SessionValidationMiddleware only runs
// once, when it connects. This filter re-checks the account on every hub call and refuses
// banned users, so a ban also stops someone who was already connected.
public sealed class BannedUserHubFilter : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        if (await IsBannedAsync(context.Context, context.ServiceProvider))
        {
            context.Context.Abort();
            throw new HubException("This account has been suspended.");
        }

        return await next(context);
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        if (await IsBannedAsync(context.Context, context.ServiceProvider))
        {
            context.Context.Abort();
            return;
        }

        await next(context);
    }

    private static async Task<bool> IsBannedAsync(HubCallerContext caller, IServiceProvider services)
    {
        string? userId = caller.User?.FindUserId();

        if (userId is null)
        {
            return true;
        }

        var db = services.GetRequiredService<AppDbContext>();
        var status = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (AccountStatus?)u.Status).FirstOrDefaultAsync();

        return status is null or AccountStatus.Banned;
    }
}
