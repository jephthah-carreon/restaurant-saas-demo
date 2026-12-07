using Demo.Jobs;

namespace Demo.Worker.Scheduling;

internal static class SchedulingExtensions
{
    private const string JobSuffix = "Job";

    /// <summary>Schedules <typeparamref name="TJob"/> every <c>Jobs:{Name}:Interval</c>, where Name is the class name without "Job".</summary>
    public static IServiceCollection AddScheduledJob<TJob>(
        this IServiceCollection services,
        IConfiguration configuration,
        TimeSpan defaultInterval)
        where TJob : class, IJob
    {
        var name = typeof(TJob).Name;
        var key = $"Jobs:{(name.EndsWith(JobSuffix, StringComparison.Ordinal) ? name[..^JobSuffix.Length] : name)}:Interval";

        services.AddScoped<TJob>();
        services.AddHostedService(provider =>
        {
            var interval = configuration.GetValue(key, defaultInterval);
            if (interval <= TimeSpan.Zero)
            {
                throw new InvalidOperationException($"{key} must be a positive time span; it is {interval}.");
            }

            return ActivatorUtilities.CreateInstance<ScheduledJobService<TJob>>(provider, interval);
        });

        return services;
    }
}
