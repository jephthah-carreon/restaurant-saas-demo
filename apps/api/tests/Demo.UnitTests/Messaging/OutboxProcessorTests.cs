using Demo.Data.Messaging;

namespace Demo.UnitTests.Messaging;

public sealed class OutboxProcessorTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(5, 32)]
    [InlineData(9, 512)]
    [InlineData(10, 900)]
    [InlineData(30, 900)]
    public void The_wait_doubles_with_each_failure_up_to_fifteen_minutes(int attempts, int seconds) =>
        OutboxProcessor.WaitAfter(attempts).ShouldBe(TimeSpan.FromSeconds(seconds));
}
