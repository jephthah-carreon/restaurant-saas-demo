using Demo.Data.JobRuns;
using Demo.Data.Locking;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Jobs;
using Demo.Worker.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Demo.UnitTests.Scheduling;

public sealed class SchedulingExtensionsTests : IDisposable
{
    private static readonly TimeSpan _defaultInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(5);

    private readonly FakeTimeProvider _time = new();
    private readonly SemaphoreSlim _runs = new(0);

    [Fact]
    public async Task The_interval_comes_from_the_jobs_configuration_section()
    {
        await using var provider = BuildProvider(new() { ["Jobs:Signal:Interval"] = "00:00:10" });
        var service = provider.GetRequiredService<IHostedService>();
        await service.StartAsync(TestContext.Current.CancellationToken);

        _time.Advance(TimeSpan.FromSeconds(10));

        (await _runs.WaitAsync(_wait, TestContext.Current.CancellationToken)).ShouldBeTrue();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_job_scheduled_to_run_at_start_runs_before_its_first_interval()
    {
        await using var provider = BuildProvider([], runAtStart: true);
        var service = provider.GetRequiredService<IHostedService>();
        await service.StartAsync(TestContext.Current.CancellationToken);

        (await _runs.WaitAsync(_wait, TestContext.Current.CancellationToken)).ShouldBeTrue();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Without_configuration_the_default_interval_applies()
    {
        await using var provider = BuildProvider([]);
        var service = provider.GetRequiredService<IHostedService>();
        await service.StartAsync(TestContext.Current.CancellationToken);

        _time.Advance(_defaultInterval - TimeSpan.FromSeconds(1));
        (await _runs.WaitAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken)).ShouldBeFalse();
        _time.Advance(TimeSpan.FromSeconds(1));

        (await _runs.WaitAsync(_wait, TestContext.Current.CancellationToken)).ShouldBeTrue();
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:00:05")]
    [InlineData("24:00:00")]
    [InlineData("15")]
    [InlineData("1.00:00:01")]
    public void An_interval_that_is_not_within_a_day_is_rejected(string interval)
    {
        using var provider = BuildProvider(new() { ["Jobs:Signal:Interval"] = interval });

        Should.Throw<InvalidOperationException>(() => provider.GetRequiredService<IHostedService>())
            .Message.ShouldContain("Jobs:Signal:Interval");
    }

    public void Dispose() => _runs.Dispose();

    private ServiceProvider BuildProvider(Dictionary<string, string?> settings, bool runAtStart = false)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection()
            .AddScoped<AuditContextHolder>()
            .AddLogging()
            .AddSingleton<TimeProvider>(_time)
            .AddSingleton<IAppLock, FreeAppLock>()
            .AddSingleton<IJobRunLog, NoRunLog>()
            .AddSingleton(_runs)
            .AddScheduledJob<SignalJob>(configuration, _defaultInterval, runAtStart)
            .BuildServiceProvider();
    }

    private sealed class SignalJob(SemaphoreSlim runs) : IJob
    {
        public Task RunAsync(CancellationToken cancellationToken)
        {
            runs.Release();
            return Task.CompletedTask;
        }
    }

    private sealed class NoRunLog : IJobRunLog
    {
        public Task<Guid> StartAsync(string job, TimeSpan interval, CancellationToken cancellationToken) => Task.FromResult(Guid.Empty);

        public Task EndAsync(Guid run, JobRunStatus status, string? failure) => Task.CompletedTask;
    }

    private sealed class FreeAppLock : IAppLock
    {
        public Task<IAsyncDisposable?> TryAcquireAsync(string resource, CancellationToken cancellationToken) =>
            Task.FromResult<IAsyncDisposable?>(new Released());

        private sealed class Released : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
