using System.Threading.RateLimiting;

namespace Demo.Api.RateLimiting;

/// <summary>
/// <see cref="RateLimiter.CreateChained"/> that also disposes the limiters it chains, so an evicted partition stops their
/// replenishment timers (the framework's chain leaves them running).
/// </summary>
internal sealed class OwnedChainedLimiter : RateLimiter
{
    private readonly RateLimiter[] _limiters;
    private readonly RateLimiter _chain;

    public OwnedChainedLimiter(params RateLimiter[] limiters)
    {
        _limiters = limiters;
        _chain = CreateChained(limiters);
    }

    public override TimeSpan? IdleDuration => _chain.IdleDuration;

    public override RateLimiterStatistics? GetStatistics() => _chain.GetStatistics();

    protected override RateLimitLease AttemptAcquireCore(int permitCount) => _chain.AttemptAcquire(permitCount);

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
        _chain.AcquireAsync(permitCount, cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _chain.Dispose();
            foreach (var limiter in _limiters)
            {
                limiter.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await _chain.DisposeAsync();
        foreach (var limiter in _limiters)
        {
            await limiter.DisposeAsync();
        }

        await base.DisposeAsyncCore();
    }
}
