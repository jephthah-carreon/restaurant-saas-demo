using Demo.Api.RateLimiting;
using Demo.Api.Realtime;
using Microsoft.Extensions.Options;

namespace Demo.IntegrationTests.Realtime;

public class LiveConnectionsTests
{
    [Fact]
    public void Customers_who_connect_at_the_same_moment_leave_the_places_for_staff()
    {
        for (var round = 0; round < 2_000; round++)
        {
            var connections = new LiveConnections(Options.Create(new RateLimitOptions { LiveConnections = 5 }));
            using var start = new Barrier(8);
            var customers = Enumerable.Range(0, 8).Select(number => new Thread(() =>
            {
                start.SignalAndWait();
                connections.TryAdd($"{number}", new(Guid.Empty, default, () => { }, () => { }));
            })).ToList();
            customers.ForEach(customer => customer.Start());
            customers.ForEach(customer => customer.Join());

            connections.All.Count.ShouldBe(4);
        }
    }
}
