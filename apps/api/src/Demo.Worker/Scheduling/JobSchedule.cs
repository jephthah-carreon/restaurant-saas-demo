namespace Demo.Worker.Scheduling;

/// <summary>How often a job runs, and whether it also runs once as soon as the worker starts.</summary>
internal sealed record JobSchedule(TimeSpan Interval, bool RunAtStart = false)
{
    private static readonly TimeSpan _firstWait = TimeSpan.FromMinutes(1);

    /// <summary>How long after this many failed runs in a row to try again: 1 min, 2 min, 4 min … at most the interval.</summary>
    public TimeSpan WaitAfter(int failures) =>
        TimeSpan.FromSeconds(Math.Min(_firstWait.TotalSeconds * Math.Pow(2, failures - 1), Interval.TotalSeconds));
}
