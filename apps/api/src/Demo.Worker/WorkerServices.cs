using Demo.Data;
using Demo.Data.JobRuns;
using Demo.Data.Locking;
using Demo.Data.Payments;
using Demo.Data.Reporting;
using Demo.Integrations.Email;
using Demo.Integrations.Media;
using Demo.Integrations.Payments;
using Demo.Jobs;
using Demo.Platform.Email;
using Demo.Platform.Telemetry;
using Demo.Worker.Scheduling;

namespace Demo.Worker;

internal static class WorkerServices
{
    /// <summary>Every scheduled job, with what they need.</summary>
    public static void AddDemoWorker(this IHostApplicationBuilder builder)
    {
        var (services, configuration) = (builder.Services, builder.Configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddDemoData();
        services.AddSingleton<IAppLock, SqlAppLock>();
        services.AddSingleton<IJobRunLog, JobRunLog>();
        services.AddScheduledJob<HeartbeatJob>(configuration, TimeSpan.FromMinutes(1));
        services.AddScheduledJob<ExpiredSessionsJob>(configuration, TimeSpan.FromHours(1), runAtStart: true);
        services.AddScheduledJob<MessagingRetentionJob>(configuration, TimeSpan.FromHours(1), runAtStart: true);
        services.AddScheduledJob<JobRunRetentionJob>(configuration, TimeSpan.FromHours(1), runAtStart: true);
        services.AddScheduledJob<SupportSessionLimitsJob>(configuration, TimeSpan.FromMinutes(1));
        services.AddEmailSenders(configuration);
        services.AddScheduledJob<EmailDeliveryJob>(configuration, TimeSpan.FromSeconds(15));
        services.AddPaymentGateway(configuration, builder.Environment);
        services.AddScheduledJob<UnpaidOrdersJob>(configuration, TimeSpan.FromMinutes(1));
        services.AddScheduledJob<VisitorRestaurantsJob>(configuration, TimeSpan.FromMinutes(1));
        services.AddScheduledJob<CustomerDetailsJob>(configuration, TimeSpan.FromHours(1), runAtStart: true);
        // Customers' mail stays in the app unless this deployment says it isn't a demo.
        services.Configure<OrderEmailOptions>(options => options.StayInApp = configuration.GetValue("Demo:Enabled", defaultValue: true));
        services.AddScoped<RefundSettling>();
        services.AddScoped<OrderEmails>();
        services.AddScoped<PaymentSettling>();
        services.AddScheduledJob<RefundsJob>(configuration, TimeSpan.FromMinutes(1));
        services.AddBlobStore(configuration);
        services.AddScheduledJob<UnusedImagesJob>(configuration, TimeSpan.FromHours(1), runAtStart: true);
        services.AddScoped<SalesSummaries>();
        services.AddScheduledJob<SalesSummariesJob>(configuration, TimeSpan.FromMinutes(15), runAtStart: true);
        services.AddScheduledJob<SalesSummaryRepairJob>(configuration, TimeSpan.FromDays(1), runAtStart: true);
        services.AddScheduledJob<AuditChainVerificationJob>(configuration, TimeSpan.FromDays(1), runAtStart: true);
        services.AddDemoTelemetry(configuration, "demo-worker").WithTracing(tracing => tracing.AddSource(JobTelemetry.SourceName));
    }
}
