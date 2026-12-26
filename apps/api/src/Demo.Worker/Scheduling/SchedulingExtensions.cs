using Demo.Jobs;

namespace Demo.Worker.Scheduling;

internal static class SchedulingExtensions
{
    private const string JobSuffix = "Job";

    /// <summary>No job runs less often, and .NET reads "24:00:00" and "24" as 24 days.</summary>
    private static readonly TimeSpan _longestInterval = TimeSpan.FromDays(1);

    /// <summary>
    /// Schedules <typeparamref name="TJob"/> every <c>Jobs:{Name}:Interval</c>, where Name is the class name without "Job",
    /// and once when the worker starts if <paramref name="runAtStart"/>, so a worker restarted more often than the interval
    /// still runs it.
    /// </summary>
    public static IServiceCollection AddScheduledJob<TJob>(
        this IServiceCollection services,
        IConfiguration configuration,
        TimeSpan defaultInterval,
        bool runAtStart = false)
        where TJob : class, IJob
    {
        var name = typeof(TJob).Name;
        var key = $"Jobs:{(name.EndsWith(JobSuffix, StringComparison.Ordinal) ? name[..^JobSuffix.Length] : name)}:Interval";

        services.AddScoped<TJob>();
        services.AddHostedService(provider =>
        {
            var interval = configuration.GetValue(key, defaultInterval);
            if (interval <= TimeSpan.Zero || interval > _longestInterval)
            {
                throw new InvalidOperationException($"{key} must be a time span of at most a day, such as 00:15:00 or 1.00:00:00; it is {interval}.");
            }

            return ActivatorUtilities.CreateInstance<ScheduledJobService<TJob>>(provider, new JobSchedule(interval, runAtStart));
        });

        return services;
    }
}
