using System.Threading.RateLimiting;

namespace Demo.Api.RateLimiting;

/// <summary>The app-wide limiter, marking the requests it refuses: the middleware doesn't say which limit a rejection came from.</summary>
internal sealed class MarkingLimiter(PartitionedRateLimiter<HttpContext> inner) : PartitionedRateLimiter<HttpContext>
{
    private static readonly object _mark = new();

    public static bool Refused(HttpContext context) => context.Items.ContainsKey(_mark);

    public override RateLimiterStatistics? GetStatistics(HttpContext resource) => inner.GetStatistics(resource);

    protected override RateLimitLease AttemptAcquireCore(HttpContext resource, int permitCount) =>
        Mark(resource, inner.AttemptAcquire(resource, permitCount));

    protected override async ValueTask<RateLimitLease> AcquireAsyncCore(HttpContext resource, int permitCount, CancellationToken cancellationToken) =>
        Mark(resource, await inner.AcquireAsync(resource, permitCount, cancellationToken));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await inner.DisposeAsync();
        await base.DisposeAsyncCore();
    }

    private static RateLimitLease Mark(HttpContext context, RateLimitLease lease)
    {
        if (lease.IsAcquired)
        {
            context.Items.Remove(_mark);
        }
        else
        {
            context.Items[_mark] = true;
        }

        return lease;
    }
}
