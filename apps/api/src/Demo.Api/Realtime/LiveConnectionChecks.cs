using Demo.Platform.Tenancy;

namespace Demo.Api.Realtime;

/// <summary>
/// Looks at every open connection now and then, as each request is looked at when it comes in: one whose session ended or
/// whose member can do something else by now is closed, however that came about. A customer's connection is closed when
/// nothing was asked on it for a while and it follows no order (D11.1 (7)).
/// </summary>
internal sealed partial class LiveConnectionChecks(
    LiveConnections connections, IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<LiveConnectionChecks> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan IdleEnd = TimeSpan.FromMinutes(15);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var tenant in connections.All.GroupBy(connection => connection.TenantId))
        {
            foreach (var idle in tenant.Where(connection => connection.SessionId is null && connection.OrderId is null && now - connection.LastCallAt >= IdleEnd))
            {
                idle.End();
            }

            try
            {
                await CheckSessionsAsync(tenant.Key, [.. tenant.Where(connection => connection.SessionId is not null)], cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, exception, tenant.Key);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunAsync(stoppingToken);
        }
    }

    private async Task CheckSessionsAsync(Guid tenantId, List<LiveConnection> open, CancellationToken cancellationToken)
    {
        if (open.Count == 0)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        foreach (var lost in await scope.ServiceProvider.GetRequiredService<LiveAccess>().FindLostAsync(tenantId, open, cancellationToken))
        {
            lost.Close();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The live connections of tenant {TenantId} couldn't be checked; trying again at the next check")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid tenantId);
}
