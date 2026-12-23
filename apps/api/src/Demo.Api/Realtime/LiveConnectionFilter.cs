using System.Security.Claims;
using Demo.Api.Access;
using Demo.Api.RateLimiting;
using Demo.Api.Support;
using Demo.Api.Tenancy;
using Demo.Data.Access;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Demo.Api.Realtime;

/// <summary>
/// Knows who is behind each connection, and gives every call on it the restaurant and the stores of whoever opened it: a
/// call runs in a scope of its own, which the request's middleware never saw.
/// </summary>
internal sealed class LiveConnectionFilter(
    LiveConnections connections, RateLimitRejections rejections, IOptions<IdentityOptions> identity, TimeProvider timeProvider) : IHubFilter
{
    private static readonly object _key = new();

    public static LiveConnection Of(HubCallerContext context) => (LiveConnection)context.Items[_key]!;

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var caller = context.Context;
        var http = caller.GetHttpContext()!;
        var tenantId = HostResolutionMiddleware.TenantOf(http);
        var connection = Open(caller, tenantId, context.Hub is BackofficeHub);

        // In the list before its access is read, so whoever changes that access from here on finds it there.
        if (!connections.TryAdd(caller.ConnectionId, connection))
        {
            rejections.Add(RateLimits.LiveConnections);
            throw new HubException("Too many connections. Try again later.");
        }

        try
        {
            // Not cut short when it is closed meanwhile: failing here would tell the page not to connect again.
            context.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
            if (connection.UserId is { } userId)
            {
                connection.Access = await context.ServiceProvider.GetRequiredService<IMemberAccessCache>()
                    .GetAsync(tenantId, userId, CancellationToken.None);
            }

            if (connection.SessionId is not null
                && await context.ServiceProvider.GetRequiredService<LiveAccess>().FindLostAsync(tenantId, [connection], CancellationToken.None) is not [])
            {
                throw new HubException("You are no longer signed in here.");
            }

            caller.Items[_key] = connection;
            await next(context);
        }
        catch
        {
            // SignalR reports no end for a connection that didn't get this far.
            connections.Remove(caller.ConnectionId);
            throw;
        }
    }

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var connection = Of(context.Context);
        if (!connection.TryCall(timeProvider.GetUtcNow()))
        {
            throw new HubException("Too many calls. Wait a minute.");
        }

        context.ServiceProvider.GetRequiredService<TenantContext>().Use(connection.TenantId);
        if (context.Hub is BackofficeHub)
        {
            context.ServiceProvider.GetRequiredService<StoreScopeContext>().Use(connection.Access?.Stores ?? StoreScope.None);
        }

        return await next(context);
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        connections.Remove(context.Context.ConnectionId);
        return next(context, exception);
    }

    private LiveConnection Open(HubCallerContext caller, Guid tenantId, bool isBackoffice)
    {
        var user = caller.User!;
        var support = isBackoffice ? SupportAuthentication.Caller(user) : null;
        var isMember = isBackoffice && support is null;
        var claims = identity.Value.ClaimsIdentity;
        var lifetime = caller.Features.GetRequiredFeature<IConnectionLifetimeNotificationFeature>();
        return new(tenantId, timeProvider.GetUtcNow(), lifetime.RequestClose, caller.Abort)
        {
            UserId = isMember ? Read(user, claims.UserIdClaimType) : null,
            SessionId = isMember ? Read(user, TenantClaimTypes.SessionId) : support?.SessionId,
            SecurityStamp = isMember ? user.FindFirst(claims.SecurityStampClaimType)?.Value : null,
            Access = support is null ? null : MemberAccessProvider.Of(support),
        };
    }

    private static Guid? Read(ClaimsPrincipal user, string claim) =>
        Guid.TryParse(user.FindFirst(claim)?.Value, out var value) ? value : null;
}
