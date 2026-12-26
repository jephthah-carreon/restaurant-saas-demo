namespace Demo.Worker.Scheduling;

/// <summary>A job on its schedule, whichever job it is.</summary>
internal interface IScheduledJobService
{
    JobSchedule Schedule { get; }
}
