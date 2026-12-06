namespace Demo.Jobs;

/// <summary>A unit of background work the worker runs on a schedule, never overlapping itself.</summary>
public interface IJob
{
    Task RunAsync(CancellationToken cancellationToken);
}
