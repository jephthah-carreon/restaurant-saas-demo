using Demo.Features.Performance;

namespace Demo.Api.Performance;

internal enum StartOutcome
{
    Started,

    /// <summary>The same comparison is running already.</summary>
    Joined,

    /// <summary>It ended less than half an hour ago, with a result or because it took too long.</summary>
    Fresh,

    /// <summary>Another comparison is running.</summary>
    Busy,

    /// <summary>This visitor started one a moment ago.</summary>
    TooSoon,
}

/// <summary>Where a comparison is.</summary>
public enum ComparisonState
{
    /// <summary>Nobody has run it since the app started.</summary>
    None,

    Running,
    Done,

    /// <summary>One of its queries took longer than a minute.</summary>
    TimedOut,

    Failed,
}

/// <param name="Outcome">What came of asking.</param>
/// <param name="Wait">How long until this visitor may start another, when that is why it didn't start.</param>
internal sealed record StartResult(StartOutcome Outcome, TimeSpan Wait = default);

/// <param name="State">Where it is.</param>
/// <param name="Step">The steps done.</param>
/// <param name="Measured">What the ways took that are done.</param>
/// <param name="Result">The last result, which stays while a new one is worked out.</param>
/// <param name="KeptUntil">Until when it isn't run again.</param>
internal sealed record ComparisonProgress(
    ComparisonState State, int Step, IReadOnlyList<WayFigures> Measured, ReportComparison? Result, DateTimeOffset? KeptUntil = null);

/// <summary>
/// The comparisons people started (D13.1 (4)). They take up to minutes, so they run in the background, one at a time in the
/// whole app, and are kept in memory only: after a restart people start another.
/// </summary>
internal sealed partial class ComparisonRuns(TimeProvider timeProvider, IHostApplicationLifetime lifetime, ILogger<ComparisonRuns> logger)
{
    /// <summary>How long a result is given again instead of measured again, and one that took too long isn't tried again. The
    /// orders never change, and a loop over every report and period would else keep the server busy all the time.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(30);

    /// <summary>How long a visitor waits before starting another.</summary>
    public static readonly TimeSpan BetweenStarts = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly Dictionary<(Guid TenantId, ComparisonRequest Request), ComparisonProgress> _last = [];
    private readonly Dictionary<Guid, DateTimeOffset> _startedAt = [];
    private (Guid TenantId, ComparisonRequest Request)? _running;

    /// <summary>The run in progress, or the last one. It never fails.</summary>
    public Task Current { get; private set; } = Task.CompletedTask;

    public ComparisonProgress? Find(Guid tenantId, ComparisonRequest request)
    {
        lock (_lock)
        {
            return _last.GetValueOrDefault((tenantId, request));
        }
    }

    /// <param name="tenantId">The restaurant.</param>
    /// <param name="request">What to compare.</param>
    /// <param name="sessionId">Who asks: the sign-in, since every visitor has the same demo account.</param>
    /// <param name="run">Compares, and tells how many steps are done and what the ways that are done took.</param>
    public StartResult Start(Guid tenantId, ComparisonRequest request, Guid sessionId, Func<Action<int, IReadOnlyList<WayFigures>>, CancellationToken, Task<ReportComparison>> run)
    {
        var key = (tenantId, request);
        lock (_lock)
        {
            var now = timeProvider.GetUtcNow();
            var last = _last.GetValueOrDefault(key);
            if (_running is { } running)
            {
                return new(running == key ? StartOutcome.Joined : StartOutcome.Busy);
            }

            if (now < last?.KeptUntil)
            {
                return new(StartOutcome.Fresh);
            }

            foreach (var session in _startedAt.Where(entry => now - entry.Value >= BetweenStarts).Select(entry => entry.Key).ToList())
            {
                _startedAt.Remove(session);
            }

            if (_startedAt.TryGetValue(sessionId, out var startedAt))
            {
                return new(StartOutcome.TooSoon, startedAt + BetweenStarts - now);
            }

            _startedAt[sessionId] = now;
            _running = key;
            _last[key] = new(ComparisonState.Running, 0, [], last?.Result);
            Current = Task.Run(() => RunAsync(key, run));
            return new(StartOutcome.Started);
        }
    }

    private async Task RunAsync((Guid TenantId, ComparisonRequest Request) key, Func<Action<int, IReadOnlyList<WayFigures>>, CancellationToken, Task<ReportComparison>> run)
    {
        ComparisonState state;
        ReportComparison? result = null;
        try
        {
            result = await run((step, measured) => Update(key, last => last with { Step = step, Measured = measured }), lifetime.ApplicationStopping);
            state = ComparisonState.Done;
        }
        catch (TimeoutException exception)
        {
            LogTimedOut(exception, key.Request.Report, key.Request.Years);
            state = ComparisonState.TimedOut;
        }
        catch (Exception) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            state = ComparisonState.Failed;
        }
#pragma warning disable CA1031 // Nobody waits for this task: whoever asks next reads that it failed.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(exception, key.Request.Report, key.Request.Years);
            state = ComparisonState.Failed;
        }

        lock (_lock)
        {
            _running = null;
            DateTimeOffset? keptUntil = state == ComparisonState.Failed ? null : timeProvider.GetUtcNow() + FreshFor;
            Update(key, last => last with { State = state, Result = result ?? last.Result, KeptUntil = keptUntil });
        }
    }

    private void Update((Guid TenantId, ComparisonRequest Request) key, Func<ComparisonProgress, ComparisonProgress> change)
    {
        lock (_lock)
        {
            _last[key] = change(_last[key]);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Comparing {Report} over {Years} years took too long")]
    private partial void LogTimedOut(Exception exception, ComparedReport report, int years);

    [LoggerMessage(Level = LogLevel.Error, Message = "Comparing {Report} over {Years} years failed")]
    private partial void LogFailed(Exception exception, ComparedReport report, int years);
}
