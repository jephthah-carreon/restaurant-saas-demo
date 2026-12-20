using System.Collections.Concurrent;

namespace Demo.Api.RateLimiting;

/// <summary>How many requests each rate limit has refused since this API instance started.</summary>
internal sealed class RateLimitRejections(TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<string, long> _counts = new(StringComparer.Ordinal);

    public DateTimeOffset Since { get; } = timeProvider.GetUtcNow();

    public void Add(string limit) => _counts.AddOrUpdate(limit, 1, (_, count) => count + 1);

    public long Of(string limit) => _counts.GetValueOrDefault(limit);
}
