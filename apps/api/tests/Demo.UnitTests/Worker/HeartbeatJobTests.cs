using Demo.Jobs;
using Microsoft.Extensions.Time.Testing;

namespace Demo.UnitTests.Worker;

public sealed class HeartbeatJobTests
{
    [Fact]
    public async Task Each_run_logs_the_time()
    {
        List<string> lines = [];
        var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));

        await new HeartbeatJob(time, new LineLogger<HeartbeatJob>(lines)).RunAsync(TestContext.Current.CancellationToken);

        lines.ShouldBe(["Information: Heartbeat at 01/02/2027 03:04:05 +00:00"]);
    }
}
