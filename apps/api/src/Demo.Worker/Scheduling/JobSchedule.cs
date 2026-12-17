namespace Demo.Worker.Scheduling;

/// <summary>How often a job runs, and whether it also runs once as soon as the worker starts.</summary>
internal sealed record JobSchedule(TimeSpan Interval, bool RunAtStart = false);
