using System.Threading.RateLimiting;
using Demo.Api.RateLimiting;

namespace Demo.IntegrationTests.RateLimiting;

public sealed class OwnedChainedLimiterTests
{
    [Fact]
    public async Task Disposing_the_chain_disposes_the_limiters_it_chains()
    {
        var minute = Window(2, TimeSpan.FromMinutes(1));
        var hour = Window(1, TimeSpan.FromHours(1));
        var chain = new OwnedChainedLimiter(minute, hour);

        using (var first = chain.AttemptAcquire())
        using (var second = chain.AttemptAcquire())
        {
            first.IsAcquired.ShouldBeTrue();
            second.IsAcquired.ShouldBeFalse();
        }

        await chain.DisposeAsync();

        Should.Throw<ObjectDisposedException>(() => minute.AttemptAcquire());
        Should.Throw<ObjectDisposedException>(() => hour.AttemptAcquire());
    }

    private static FixedWindowRateLimiter Window(int permits, TimeSpan window) =>
        new(new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 });
}
