using System.Globalization;
using System.Threading.RateLimiting;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Api.Tenancy;
using Demo.Platform.Errors;

namespace Demo.Api.Reports;

/// <summary>
/// Holds back a report that has no summary in the restaurant with a million orders, where one read keeps the database busy
/// for seconds and anybody can sign in. All its visitors share the limit: a few a minute, one after the other.
/// </summary>
internal sealed class LiveReportLimit : IDisposable
{
    private const int PerMinute = 10;

    private readonly OwnedChainedLimiter _limiter = new(
        new FixedWindowRateLimiter(new() { PermitLimit = PerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }),
        new ConcurrencyLimiter(new() { PermitLimit = 1, QueueLimit = 4 }));

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!HostResolutionMiddleware.IsReadOnly(http))
        {
            return await next(context);
        }

        using var lease = await _limiter.AcquireAsync(1, http.RequestAborted);
        if (lease.IsAcquired)
        {
            return await next(context);
        }

        var wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : TimeSpan.FromSeconds(10);
        http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        return ApiProblems.For(ErrorCatalogue.RateLimited, "Many people are reading this report. Try again in a minute.");
    }

    public void Dispose() => _limiter.Dispose();
}
