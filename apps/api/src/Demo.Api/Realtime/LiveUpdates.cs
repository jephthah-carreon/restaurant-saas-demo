using Demo.Api.Access;
using Demo.Api.RateLimiting;
using Demo.Api.Support;
using Demo.Api.Tenancy;
using Demo.Data.Messaging;
using Demo.Platform.Json;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.SignalR;

namespace Demo.Api.Realtime;

/// <summary>
/// Changes pushed to open pages (D11.1): the outbox hands each to a handler here, which sends it to whoever watches. One
/// API instance knows all connections; more would need a backplane.
/// </summary>
internal static class LiveUpdates
{
    private const int MaxMessageBytes = 8 * 1024;

    public static IServiceCollection AddLiveUpdates(this IServiceCollection services)
    {
        services.AddSignalR(options =>
            {
                options.MaximumReceiveMessageSize = MaxMessageBytes;
                options.AddFilter<LiveConnectionFilter>();
            })
            .AddJsonProtocol(options => JsonDefaults.Apply(options.PayloadSerializerOptions));
        services.AddSingleton<LiveConnections>();
        services.AddScoped<LiveAccess>();
        services.AddSingleton<LiveConnectionFilter>();
        services.AddSingleton<LiveConnectionChecks>();
        services.AddHostedService(provider => provider.GetRequiredService<LiveConnectionChecks>());
        services.AddOutboxHandler<OrderChanged, OrderChangedHandler>();
        services.AddOutboxHandler<MenuChanged, MenuChangedHandler>();
        return services;
    }

    public static void Map(RouteGroupBuilder hubs)
    {
        hubs.MapHub<BackofficeHub>("/backoffice").RequireSignedIn().AllowSupportSession().ReadsByItself().RequireRateLimiting(RateLimits.LiveConnections);
        hubs.MapHub<StorefrontHub>("/storefront").WithMetadata(new ServesCustomers()).AllowAnonymousAccess().AllowSupportSession().RequireRateLimiting(RateLimits.LiveConnections);
    }
}
