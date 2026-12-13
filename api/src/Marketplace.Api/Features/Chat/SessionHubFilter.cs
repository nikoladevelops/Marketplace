using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Features.Chat;

// A WebSocket stays open for hours, so SessionValidationMiddleware only runs once, when it connects.
// This filter repeats the same check on every hub call: a ban, password change or
// "log out everywhere" also stops a connection that was already open.
public sealed class SessionHubFilter : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        if (!await IsValidAsync(context.Context, context.ServiceProvider))
        {
            context.Context.Abort();
            throw new HubException("Your session has ended. Please sign in again.");
        }

        return await next(context);
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        if (!await IsValidAsync(context.Context, context.ServiceProvider))
        {
            context.Context.Abort();
            return;
        }

        await next(context);
    }

    private static async Task<bool> IsValidAsync(HubCallerContext caller, IServiceProvider services)
    {
        if (caller.User?.FindUserId() is null)
        {
            return false;
        }

        var db = services.GetRequiredService<AppDbContext>();
        var identity = services.GetRequiredService<IOptions<IdentityOptions>>().Value;

        return await Sessions.CheckAsync(caller.User, db, identity, caller.ConnectionAborted) == SessionState.Valid;
    }
}
