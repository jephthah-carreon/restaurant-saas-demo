using System.Collections.Concurrent;
using Demo.Api.RateLimiting;
using Demo.Platform.Access;
using Microsoft.Extensions.Options;

namespace Demo.Api.Realtime;

/// <summary>An open connection to a hub, and who is behind it.</summary>
/// <param name="tenantId">The restaurant whose host it was opened on.</param>
/// <param name="openedAt">When it was opened.</param>
/// <param name="close">Ends it, and lets the page connect again.</param>
/// <param name="end">Ends it for good.</param>
internal sealed class LiveConnection(Guid tenantId, DateTimeOffset openedAt, Action close, Action end)
{
    private static readonly TimeSpan _minute = TimeSpan.FromMinutes(1);
    private const int CallsPerMinute = 30;

    private DateTimeOffset _windowStart = openedAt;
    private int _calls;

    public Guid TenantId { get; } = tenantId;

    /// <summary>The account signed in; <see langword="null"/> for a customer and a support session.</summary>
    public Guid? UserId { get; init; }

    /// <summary>The staff or support session it belongs to; <see langword="null"/> for a customer.</summary>
    public Guid? SessionId { get; init; }

    /// <summary>The account's security stamp when it signed in; another password or "sign out everywhere" changes it.</summary>
    public string? SecurityStamp { get; init; }

    /// <summary>What the member could do when it was opened. It ends when that changes, and the page opens a new one.</summary>
    public MemberAccess? Access { get; set; }

    public DateTimeOffset LastCallAt { get; private set; } = openedAt;

    /// <summary>What a customer's page shows: the group of a store's menu, or of the restaurant's stores.</summary>
    public string? MenuGroup { get; set; }

    /// <summary>The order a customer follows, until it is finished.</summary>
    public Guid? OrderId { get; set; }

    /// <summary>Ends it because of who is behind it. The page connects again by itself, and is let in or not.</summary>
    public void Close() => close();

    /// <summary>Ends it because nobody uses it. The page connects again when it needs to.</summary>
    public void End() => end();

    /// <summary>Counts a call; <see langword="false"/> when there were too many this minute. A connection's calls run one at a time.</summary>
    public bool TryCall(DateTimeOffset now)
    {
        LastCallAt = now;
        if (now - _windowStart >= _minute)
        {
            (_windowStart, _calls) = (now, 0);
        }

        return ++_calls <= CallsPerMinute;
    }
}

/// <summary>Every connection open on this API instance, so the ones that lose their access can be closed (D11.1 (3)).</summary>
internal sealed class LiveConnections(IOptions<RateLimitOptions> limits)
{
    private readonly ConcurrentDictionary<string, LiveConnection> _open = new(StringComparer.Ordinal);
    private readonly Lock _adding = new();

    public IReadOnlyCollection<LiveConnection> All => [.. _open.Values];

    /// <summary>
    /// <see langword="false"/> when this instance has no place left, whatever the connection runs over. One place in five is
    /// kept for staff, so customers' pages can't push a kitchen off its live board.
    /// </summary>
    public bool TryAdd(string id, LiveConnection connection)
    {
        var places = limits.Value.LiveConnections;
        lock (_adding)
        {
            return _open.Count < (connection.SessionId is null ? places - (places / 5) : places) && _open.TryAdd(id, connection);
        }
    }

    public void Remove(string id) => _open.TryRemove(id, out _);

    public void CloseSession(Guid sessionId) => Close(connection => connection.SessionId == sessionId);

    public void CloseUser(Guid tenantId, Guid userId, Guid? exceptSessionId = null) => Close(connection =>
        connection.TenantId == tenantId && connection.UserId == userId && connection.SessionId != exceptSessionId);

    /// <summary>Closes every staff member's connections; customers and support sessions keep theirs.</summary>
    public void CloseStaff(Guid tenantId) => Close(connection => connection.TenantId == tenantId && connection.UserId is not null);

    /// <summary>The order is finished, so nobody has a reason to stay connected for it.</summary>
    public void StopFollowing(Guid orderId)
    {
        foreach (var connection in All.Where(connection => connection.OrderId == orderId))
        {
            connection.OrderId = null;
        }
    }

    private void Close(Func<LiveConnection, bool> which)
    {
        foreach (var connection in All.Where(which))
        {
            connection.Close();
        }
    }
}
