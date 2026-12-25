using Demo.Api.Performance;
using Demo.Features.Performance;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Performance;

/// <summary>Who may start a comparison, and when: one at a time, not too often, and not again while the last is fresh (D13.1 (4)).</summary>
public sealed class ComparisonRunsTests
{
    private static readonly Guid _tenant = Guid.CreateVersion7();
    private static readonly Guid _ana = Guid.CreateVersion7();
    private static readonly Guid _ben = Guid.CreateVersion7();
    private static readonly ComparisonRequest _days = new(ComparedReport.Days, 1);
    private static readonly ComparisonRequest _taxes = new(ComparedReport.Taxes, 3);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 26, 1, 0, 0, TimeSpan.Zero));
    private readonly ComparisonRuns _runs;
    private TaskCompletionSource<ReportComparison> _work = new();

    public ComparisonRunsTests() => _runs = new(_time, new Lifetime(), NullLogger<ComparisonRuns>.Instance);

    [Fact]
    public async Task A_run_shows_its_steps_and_then_its_result()
    {
        _runs.Find(_tenant, _days).ShouldBeNull();

        var started = _runs.Start(_tenant, _days, _ana, (progress, _) =>
        {
            progress(4);
            return _work.Task;
        });

        started.Outcome.ShouldBe(StartOutcome.Started);
        _runs.Find(_tenant, _days).ShouldNotBeNull().Step.ShouldBe(4);
        _runs.Find(_tenant, _days)!.State.ShouldBe(ComparisonState.Running);
        var result = await EndAsync();
        _runs.Find(_tenant, _days)!.State.ShouldBe(ComparisonState.Done);
        _runs.Find(_tenant, _days)!.Result.ShouldBe(result);
        _runs.Find(Guid.CreateVersion7(), _days).ShouldBeNull();
    }

    [Fact]
    public async Task Only_one_runs_at_a_time_and_asking_for_the_same_one_joins_it()
    {
        Start(_days, _ana).ShouldBe(StartOutcome.Started);

        Start(_days, _ben).ShouldBe(StartOutcome.Joined);
        Start(_taxes, _ben).ShouldBe(StartOutcome.Busy);
        await EndAsync();
        Start(_taxes, _ben).ShouldBe(StartOutcome.Started);
    }

    [Fact]
    public async Task A_member_starts_one_in_ten_seconds()
    {
        Start(_days, _ana);
        await EndAsync();

        _time.Advance(TimeSpan.FromSeconds(4));
        var soon = _runs.Start(_tenant, _taxes, _ana, (_, _) => _work.Task);
        soon.Outcome.ShouldBe(StartOutcome.TooSoon);
        soon.Wait.ShouldBe(TimeSpan.FromSeconds(6));
        _time.Advance(TimeSpan.FromSeconds(6));
        Start(_taxes, _ana).ShouldBe(StartOutcome.Started);
    }

    [Fact]
    public async Task A_result_is_given_again_for_a_minute()
    {
        Start(_days, _ana);
        await EndAsync();

        _time.Advance(TimeSpan.FromSeconds(59));
        Start(_days, _ben).ShouldBe(StartOutcome.Fresh);
        _time.Advance(TimeSpan.FromSeconds(1));
        Start(_days, _ben).ShouldBe(StartOutcome.Started);
        // The last result stays readable until the new one is there.
        _runs.Find(_tenant, _days)!.Result.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(true, ComparisonState.TimedOut)]
    [InlineData(false, ComparisonState.Failed)]
    public async Task One_that_fails_says_so_and_the_next_can_start(bool timesOut, ComparisonState state)
    {
        Start(_days, _ana);

        _work.SetException(timesOut ? new TimeoutException() : new InvalidOperationException());
        await _runs.Current;

        _runs.Find(_tenant, _days)!.State.ShouldBe(state);
        Start(_days, _ben).ShouldBe(StartOutcome.Started);
    }

    private StartOutcome Start(ComparisonRequest request, Guid member) => _runs.Start(_tenant, request, member, (_, _) => _work.Task).Outcome;

    private async Task<ReportComparison> EndAsync()
    {
        var result = new ReportComparison(
            _days, new(2026, 1, 1), new(2026, 12, 25), _time.GetUtcNow().UtcDateTime, [], new("SQL Server 2025", "Express Edition", 1, null));
        _work.SetResult(result);
        await _runs.Current;
        _work = new();
        return result;
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }
}
