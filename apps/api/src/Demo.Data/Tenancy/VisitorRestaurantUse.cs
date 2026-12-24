using System.Collections.Concurrent;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Tenancy;

/// <summary>
/// Notes that a visitor's own restaurant is in use, so it keeps its place (D21.1 (4)). Each node writes at most once every
/// five minutes for a restaurant.
/// </summary>
public sealed partial class VisitorRestaurantUse(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<VisitorRestaurantUse> logger)
{
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<Guid, DateTime> _noted = new();

    /// <summary>Returns <see langword="false"/> when the restaurant was cleared away, which the host cache may not know yet.</summary>
    public async ValueTask<bool> NoteAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (_noted.TryGetValue(tenantId, out var noted) && now - noted < _interval)
        {
            return true;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var isThere = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().DemoSlots
                .Where(slot => slot.TenantId == tenantId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(slot => slot.LastUsedAtUtc, now), cancellationToken) > 0;
            if (!isThere)
            {
                _noted.TryRemove(tenantId, out _);
                return false;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The visitor's request doesn't fail for it; the next note is five minutes away, well inside the two hours.
            LogNotNoted(logger, exception, tenantId);
        }

        _noted[tenantId] = now;
        foreach (var (other, at) in _noted)
        {
            if (now - at > DemoSlot.Lifetime)
            {
                _noted.TryRemove(other, out _);
            }
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Couldn't note that the visitor's restaurant {TenantId} is in use")]
    private static partial void LogNotNoted(ILogger logger, Exception exception, Guid tenantId);
}
