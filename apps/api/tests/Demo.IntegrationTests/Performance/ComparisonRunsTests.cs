using Demo.Api.Performance;
using Demo.Features.Performance;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Performance;

/// <summary>Who may start a comparison, and when: one at a time, not too often, and not again while the last is fresh (D13.1 (4)).</summary>
public sealed class ComparisonRunsTests : IDisposable
{
    private static readonly Guid _tenant = Guid.CreateVersion7();
    private static readonly Guid _ana = Guid.CreateVersion7();
    private static readonly Guid _ben = Guid.CreateVersion7();
    private static readonly ComparisonRequest _days = new(ComparedReport.Days, 1);
    private static readonly ComparisonRequest _taxes = new(ComparedReport.Taxes, 3);

    private static readonly WayFigures _orders = new(ReportWay.Orders, [3, 1, 2], 10, 20, 5, 0);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 26, 1, 0, 0, TimeSpan.Zero));
    private readonly Lifetime _lifetime = new();
    private readonly Written _log = new();
    private readonly ComparisonRuns _runs;
    private TaskCompletionSource<ReportComparison> _work = new();

    public ComparisonRunsTests() => _runs = new(_time, _lifetime, _log);

    public void Dispose() => _lifetime.Dispose();

    [Fact]
    public async Task A_run_shows_its_steps_and_then_its_result()
    {
        _runs.Find(_tenant, _days).ShouldBeNull();

        var reported = new TaskCompletionSource();
        var started = _runs.Start(_tenant, _days, _ana, (progress, _) =>
        {
            progress(4, [_orders]);
            reported.SetResult();
            return _work.Task;
        });
        await reported.Task;

        started.Outcome.ShouldBe(StartOutcome.Started);
        _runs.Find(_tenant, _days).ShouldNotBeNull().Step.ShouldBe(4);
        _runs.Find(_tenant, _days)!.Measured.ShouldBe([_orders]);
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
    public async Task A_visitor_starts_one_in_ten_seconds()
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
    public async Task A_result_is_given_again_for_half_an_hour()
    {
        Start(_days, _ana);
        await EndAsync();

        _time.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1));
        Start(_days, _ben).ShouldBe(StartOutcome.Fresh);
        _time.Advance(TimeSpan.FromSeconds(1));
        Start(_days, _ben).ShouldBe(StartOutcome.Started);
        // The last result stays readable until the new one is there.
        _runs.Find(_tenant, _days)!.Result.ShouldNotBeNull();
    }

    [Fact]
    public async Task One_that_fails_says_so_and_the_next_can_start()
    {
        Start(_days, _ana);

        _work.SetException(new InvalidOperationException());
        await _runs.Current;

        _runs.Find(_tenant, _days)!.State.ShouldBe(ComparisonState.Failed);
        _runs.Find(_tenant, _days)!.KeptUntil.ShouldBeNull();
        Start(_days, _ben).ShouldBe(StartOutcome.Started);
    }

    [Fact]
    public async Task One_that_takes_too_long_is_not_tried_again_for_half_an_hour()
    {
        Start(_days, _ana);

        _work.SetException(new TimeoutException());
        await _runs.Current;

        _runs.Find(_tenant, _days)!.State.ShouldBe(ComparisonState.TimedOut);
        _runs.Find(_tenant, _days)!.KeptUntil.ShouldBe(_time.GetUtcNow() + TimeSpan.FromMinutes(30));
        _time.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1));
        Start(_days, _ben).ShouldBe(StartOutcome.Fresh);
        _time.Advance(TimeSpan.FromSeconds(1));
        _work = new();
        Start(_days, _ben).ShouldBe(StartOutcome.Started);
    }

    [Fact]
    public async Task One_that_ends_with_the_app_is_no_error()
    {
        _runs.Start(_tenant, _days, _ana, async (_, stopping) =>
        {
            await Task.Delay(Timeout.Infinite, stopping);
            return null!;
        });

        _lifetime.StopApplication();
        await _runs.Current;

        _log.Lines.ShouldBeEmpty();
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

    private sealed class Written : ILogger<ComparisonRuns>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    private sealed class Lifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => _stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();

        public void Dispose() => _stopping.Dispose();
    }
}
