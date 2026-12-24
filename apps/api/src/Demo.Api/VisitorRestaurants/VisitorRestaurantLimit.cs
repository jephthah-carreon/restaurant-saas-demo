using System.Globalization;
using System.Threading.RateLimiting;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Demo.Api.VisitorRestaurants;

/// <summary>
/// How many restaurants one address can make in a day (D21.2). Unlike the other limits it counts what was made, so a
/// refused name doesn't cost the visitor their only one.
/// </summary>
internal sealed class VisitorRestaurantLimit(IOptions<RateLimitOptions> options, RateLimitRejections rejections) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(address =>
        RateLimitPartition.GetFixedWindowLimiter(address, _ => new()
        {
            PermitLimit = options.Value.VisitorRestaurantsPerIpPerDay,
            Window = TimeSpan.FromDays(1),
            QueueLimit = 0,
        }));

    /// <summary>Counts one more for the request's address, or answers that it has had its share.</summary>
    public ProblemHttpResult? Take(HttpContext context)
    {
        using var lease = _limiter.AttemptAcquire(RateLimits.ClientAddress(context));
        if (lease.IsAcquired)
        {
            return null;
        }

        rejections.Add(RateLimits.VisitorRestaurants);
        if (lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
        {
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        return ApiProblems.For(
            ErrorCatalogue.RateLimited, "This address has made its restaurant for today. Try again tomorrow, or look around the shared ones.");
    }

    public void Dispose() => _limiter.Dispose();
}
