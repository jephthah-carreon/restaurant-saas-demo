using System.Collections.Concurrent;
using System.Diagnostics;
using Demo.Data.JobRuns;
using Demo.Data.Locking;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Jobs;
using Demo.UnitTests.Worker;
using Demo.Worker.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.UnitTests.Scheduling;

public sealed class ScheduledJobServiceTests : IDisposable
{
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(5);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeAppLock _appLock = new();
    private readonly JobRuns _runs = new();
    private readonly FakeRunLog _log = new();
    private readonly List<string> _lines = [];
    private readonly ServiceProvider _services;

    public ScheduledJobServiceTests() =>
        _services = new ServiceCollection()
            .AddSingleton(_runs)
            .AddScoped<AuditContextHolder>()
            .AddScoped<AuditedJob>()
            .AddScoped<CountingJob>()
            .AddScoped<FailingJob>()
            .AddScoped<FailingOnceJob>()
            .AddScoped<BlockingJob>()
            .AddScoped<FailingAtStopJob>()
            .AddScoped<FindingJob>()
            .BuildServiceProvider();

    [Fact]
    public async Task Runs_the_job_once_per_interval()
    {
        using var service = CreateService<CountingJob>();
        await service.StartAsync(TestContext.Current.CancellationToken);

        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();
        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();

        await service.StopAsync(TestContext.Current.CancellationToken);
        _runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_job_that_runs_at_start_runs_once_when_the_worker_starts_then_each_interval()
    {
        using var service = CreateService<CountingJob>(runAtStart: true);
        await service.StartAsync(TestContext.Current.CancellationToken);

        (await _runs.WaitAsync(_wait)).ShouldBeTrue();
        _runs.Count.ShouldBe(1);
        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();

        await service.StopAsync(TestContext.Current.CancellationToken);
        _runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Skips_the_run_while_another_holder_has_the_lock()
    {
        _appLock.HeldElsewhere = true;
        using var service = CreateService<CountingJob>();

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _runs.Count.ShouldBe(0);
        _appLock.Requests.ShouldBe(["job:CountingJob"]);
        _log.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Releases_the_lock_after_the_run()
    {
        using var service = CreateService<CountingJob>();

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _runs.Count.ShouldBe(1);
        _appLock.Released.ShouldBe(1);
    }

    [Fact]
    public async Task A_failing_job_does_not_stop_the_schedule_and_still_releases_the_lock()
    {
        using var service = CreateService<FailingJob>();

        await Should.NotThrowAsync(() => service.RunOnceAsync(TestContext.Current.CancellationToken));

        _appLock.Released.ShouldBe(1);
    }

    [Fact]
    public async Task The_schedule_keeps_running_after_a_failed_run()
    {
        using var service = CreateService<FailingOnceJob>();
        await service.StartAsync(TestContext.Current.CancellationToken);

        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();
        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();

        await service.StopAsync(TestContext.Current.CancellationToken);
        _runs.Count.ShouldBe(2);
        _appLock.Released.ShouldBe(2);
    }

    [Fact]
    public async Task A_failed_run_is_tried_again_long_before_a_daily_interval()
    {
        using var service = CreateService<FailingOnceJob>(runAtStart: true, interval: TimeSpan.FromDays(1));
        await service.StartAsync(TestContext.Current.CancellationToken);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();

        (await TimeUntilNextRunAsync(TimeSpan.FromMinutes(10))).ShouldNotBeNull().ShouldBeInRange(TimeSpan.FromSeconds(50), TimeSpan.FromMinutes(2));

        (await TimeUntilNextRunAsync(TimeSpan.FromMinutes(10))).ShouldBeNull();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_run_that_cant_take_its_lock_is_tried_again_too()
    {
        _appLock.Failures = 1;
        using var service = CreateService<CountingJob>(runAtStart: true, interval: TimeSpan.FromDays(1));
        await service.StartAsync(TestContext.Current.CancellationToken);

        (await TimeUntilNextRunAsync(TimeSpan.FromMinutes(10))).ShouldNotBeNull();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_wait_after_failures_grows_up_to_the_interval()
    {
        var day = new JobSchedule(TimeSpan.FromDays(1));

        day.WaitAfter(failures: 1).ShouldBe(TimeSpan.FromMinutes(1));
        day.WaitAfter(failures: 3).ShouldBe(TimeSpan.FromMinutes(4));
        day.WaitAfter(failures: 100).ShouldBe(TimeSpan.FromDays(1));
        new JobSchedule(TimeSpan.FromSeconds(15)).WaitAfter(failures: 1).ShouldBe(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task A_lock_that_cant_be_released_does_not_make_a_good_run_a_failed_one()
    {
        _appLock.ReleaseFails = true;
        using var service = CreateService<CountingJob>();

        (await service.RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
    }

    [Fact]
    public async Task Stopping_cancels_a_running_job_and_releases_its_lock()
    {
        using var service = CreateService<BlockingJob>();
        await service.StartAsync(TestContext.Current.CancellationToken);
        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();

        await service.StopAsync(TestContext.Current.CancellationToken).WaitAsync(_wait, TestContext.Current.CancellationToken);

        _appLock.Released.ShouldBe(1);
        _log.Entries.ShouldBe(["start BlockingJob every 60s", "Stopped "]);
        service.ExecuteTask.ShouldNotBeNull().IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task A_job_that_fails_while_it_is_stopped_is_recorded_with_its_error()
    {
        using var service = CreateService<FailingAtStopJob>();
        await service.StartAsync(TestContext.Current.CancellationToken);
        _time.Advance(_interval);
        (await _runs.WaitAsync(_wait)).ShouldBeTrue();

        await service.StopAsync(TestContext.Current.CancellationToken).WaitAsync(_wait, TestContext.Current.CancellationToken);

        _log.Entries.ShouldBe(["start FailingAtStopJob every 60s", "Stopped InvalidOperationException: Last save failed."]);
    }

    [Fact]
    public async Task A_job_that_did_its_work_and_found_a_problem_is_not_tried_again_early()
    {
        using var service = CreateService<FindingJob>();

        (await service.RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        _log.Entries.ShouldBe(["start FindingJob every 60s", "Failed JobFoundProblemException: Something is broken."]);
        _lines.ShouldBe(["Error: Job FindingJob failed"]);
    }

    [Fact]
    public async Task What_goes_wrong_is_logged()
    {
        using var failing = CreateService<FailingJob>();
        await failing.RunOnceAsync(TestContext.Current.CancellationToken);
        _appLock.Failures = 1;
        using var counting = CreateService<CountingJob>();
        await counting.RunOnceAsync(TestContext.Current.CancellationToken);
        _log.StartFails = true;
        _appLock.ReleaseFails = true;
        await counting.RunOnceAsync(TestContext.Current.CancellationToken);

        _lines.ShouldBe(
        [
            "Error: Job FailingJob failed",
            "Error: Job CountingJob failed",
            "Warning: A run of CountingJob couldn't be recorded",
            "Warning: The lock of CountingJob couldn't be released",
        ]);
    }

    [Fact]
    public async Task Each_run_is_recorded_with_its_interval_and_how_it_ended()
    {
        using var counting = CreateService<CountingJob>();
        using var failing = CreateService<FailingJob>();

        await counting.RunOnceAsync(TestContext.Current.CancellationToken);
        await failing.RunOnceAsync(TestContext.Current.CancellationToken);

        _log.Entries.ShouldBe(
        [
            "start CountingJob every 60s", "Succeeded ",
            "start FailingJob every 60s", "Failed InvalidOperationException: Job failed.",
        ]);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_run_goes_ahead_when_it_cant_be_recorded(bool startFails, bool endFails)
    {
        _log.StartFails = startFails;
        _log.EndFailures = endFails ? int.MaxValue : 0;
        using var service = CreateService<CountingJob>();

        await Should.NotThrowAsync(() => RunThroughRetriesAsync(service));

        _runs.Count.ShouldBe(1);
        _appLock.Released.ShouldBe(1);
    }

    [Fact]
    public async Task The_end_is_recorded_again_when_the_first_tries_fail()
    {
        _log.EndFailures = 2;
        using var service = CreateService<CountingJob>();

        await RunThroughRetriesAsync(service);

        _log.Entries.ShouldBe(["start CountingJob every 60s", "Succeeded "]);
    }

    [Fact]
    public async Task Each_run_is_a_span_and_a_failed_run_is_marked_as_an_error()
    {
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Demo.Worker.Jobs",
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        using var counting = CreateService<CountingJob>();
        using var failing = CreateService<FailingJob>();

        await counting.RunOnceAsync(TestContext.Current.CancellationToken);
        await failing.RunOnceAsync(TestContext.Current.CancellationToken);

        spans.Where(span => span.DisplayName is "job CountingJob" or "job FailingJob")
            .Select(span => (span.DisplayName, span.Status))
            .ShouldBe(
        [
            ("job CountingJob", ActivityStatusCode.Unset),
            ("job FailingJob", ActivityStatusCode.Error),
        ]);
    }

    public void Dispose()
    {
        _services.Dispose();
        _runs.Dispose();
    }

    /// <summary>How long after now the next run starts, or <see langword="null"/> when none does within the limit.</summary>
    private async Task<TimeSpan?> TimeUntilNextRunAsync(TimeSpan limit)
    {
        var step = TimeSpan.FromSeconds(10);
        for (var passed = step; passed <= limit; passed += step)
        {
            _time.Advance(step);
            if (await _runs.WaitAsync(TimeSpan.FromMilliseconds(20)))
            {
                return passed;
            }
        }

        return null;
    }

    private ScheduledJobService<TJob> CreateService<TJob>(bool runAtStart = false, TimeSpan? interval = null)
        where TJob : class, IJob =>
        new(
            _services.GetRequiredService<IServiceScopeFactory>(),
            _appLock,
            _log,
            _time,
            new JobSchedule(interval ?? _interval, runAtStart),
            new LineLogger<ScheduledJobService<TJob>>(_lines));

    private sealed class JobRuns : IDisposable
    {
        private readonly SemaphoreSlim _signal = new(0);
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Record()
        {
            Interlocked.Increment(ref _count);
            _signal.Release();
        }

        public Task<bool> WaitAsync(TimeSpan timeout) => _signal.WaitAsync(timeout, TestContext.Current.CancellationToken);

        public void Dispose() => _signal.Dispose();
    }

    [Fact]
    public async Task Each_run_is_audited_as_system_work_named_for_the_job()
    {
        using var service = CreateService<AuditedJob>();

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        AuditedJob.Seen.ShouldNotBeNull();
        AuditedJob.Seen.ActorType.ShouldBe(ActorType.System);
        AuditedJob.Seen.ActorName.ShouldBe("job:AuditedJob");
    }

    private sealed class AuditedJob(AuditContextHolder audit) : IJob
    {
        public static IAuditContext? Seen { get; private set; }

        public Task RunAsync(CancellationToken cancellationToken)
        {
            Seen = audit.Current;
            return Task.CompletedTask;
        }
    }

    private sealed class CountingJob(JobRuns runs) : IJob
    {
        public Task RunAsync(CancellationToken cancellationToken)
        {
            runs.Record();
            return Task.CompletedTask;
        }
    }

    private sealed class FailingJob : IJob
    {
        public Task RunAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("Job failed.");
    }

    private sealed class FailingOnceJob(JobRuns runs) : IJob
    {
        public Task RunAsync(CancellationToken cancellationToken)
        {
            runs.Record();
            return runs.Count == 1 ? throw new InvalidOperationException("First run failed.") : Task.CompletedTask;
        }
    }

    private sealed class FindingJob : IJob
    {
        public Task RunAsync(CancellationToken cancellationToken) => throw new JobFoundProblemException("Something is broken.");
    }

    private sealed class FailingAtStopJob(JobRuns runs) : IJob
    {
        public async Task RunAsync(CancellationToken cancellationToken)
        {
            runs.Record();
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new InvalidOperationException("Last save failed.");
        }
    }

    private sealed class BlockingJob(JobRuns runs) : IJob
    {
        public Task RunAsync(CancellationToken cancellationToken)
        {
            runs.Record();
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    private async Task RunThroughRetriesAsync(ScheduledJobService<CountingJob> service)
    {
        var run = service.RunOnceAsync(TestContext.Current.CancellationToken);
        while (!run.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        await run;
    }

    private sealed class FakeRunLog : IJobRunLog
    {
        public bool StartFails { get; set; }

        public int EndFailures { get; set; }

        public List<string> Entries { get; } = [];

        public Task<Guid> StartAsync(string job, TimeSpan interval, CancellationToken cancellationToken)
        {
            Entries.Add($"start {job} every {interval.TotalSeconds}s");
            return StartFails ? throw new InvalidOperationException("No database.") : Task.FromResult(Guid.NewGuid());
        }

        public Task EndAsync(Guid run, JobRunStatus status, string? failure)
        {
            if (EndFailures-- > 0)
            {
                throw new InvalidOperationException("No database.");
            }

            Entries.Add($"{status} {failure}");
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAppLock : IAppLock
    {
        private int _released;

        public bool HeldElsewhere { get; set; }

        public int Failures { get; set; }

        public bool ReleaseFails { get; set; }

        public List<string> Requests { get; } = [];

        public int Released => _released;

        public Task<IAsyncDisposable?> TryAcquireAsync(string resource, CancellationToken cancellationToken)
        {
            Requests.Add(resource);
            if (Failures-- > 0)
            {
                throw new InvalidOperationException("No database.");
            }

            return Task.FromResult<IAsyncDisposable?>(HeldElsewhere ? null : new Handle(this));
        }

        private sealed class Handle(FakeAppLock owner) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                Interlocked.Increment(ref owner._released);
                return owner.ReleaseFails ? throw new InvalidOperationException("Connection lost.") : ValueTask.CompletedTask;
            }
        }
    }
}
