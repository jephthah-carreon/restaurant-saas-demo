namespace Demo.Platform.Jobs;

public enum JobRunStatus
{
    Running = 0,
    Succeeded = 1,
    Failed = 2,

    /// <summary>The worker stopped before the run ended, or the end couldn't be recorded.</summary>
    Stopped = 3,
}

/// <summary>One run of a scheduled job, for the admin app's health page (D3.2). The worker writes these rows, so they have no standard columns.</summary>
public sealed class JobRun
{
    public const int MaxJobLength = 100;
    public const int MaxErrorLength = 1000;

    public Guid Id { get; init; }

    /// <summary>The job's class name, such as <c>EmailDeliveryJob</c>.</summary>
    public required string Job { get; init; }

    public DateTime StartedAtUtc { get; init; }

    /// <summary>How often the job was scheduled when it ran, so a reader can tell when the next run is late.</summary>
    public int IntervalSeconds { get; init; }

    /// <summary>When the run ended; <see langword="null"/> while it runs, or when the worker stopped without saying so.</summary>
    public DateTime? EndedAtUtc { get; set; }

    public JobRunStatus Status { get; set; }

    /// <summary>The exception of a failed run, cut to <see cref="MaxErrorLength"/>.</summary>
    public string? Error { get; set; }
}
