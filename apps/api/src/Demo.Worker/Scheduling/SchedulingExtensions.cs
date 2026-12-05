using Demo.Jobs;

namespace Demo.Worker.Scheduling;

internal static class SchedulingExtensions
{
    public static IServiceCollection AddScheduledJob<TJob>(this IServiceCollection services, TimeSpan interval)
        where TJob : class, IJob
    {
        services.AddScoped<TJob>();
        services.AddHostedService(provider =>
            ActivatorUtilities.CreateInstance<ScheduledJobService<TJob>>(provider, interval));

        return services;
    }
}
