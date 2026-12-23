using Demo.Data;
using Demo.Data.JobRuns;
using Demo.Data.Locking;
using Demo.Integrations.Email;
using Demo.Integrations.Media;
using Demo.Integrations.Payments;
using Demo.Jobs;
using Demo.Platform.Telemetry;
using Demo.Worker.Scheduling;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDemoData();
builder.Services.AddSingleton<IAppLock, SqlAppLock>();
builder.Services.AddSingleton<IJobRunLog, JobRunLog>();
builder.Services.AddScheduledJob<HeartbeatJob>(builder.Configuration, TimeSpan.FromMinutes(1));
builder.Services.AddScheduledJob<ExpiredSessionsJob>(builder.Configuration, TimeSpan.FromHours(1));
builder.Services.AddScheduledJob<MessagingRetentionJob>(builder.Configuration, TimeSpan.FromHours(1));
builder.Services.AddScheduledJob<JobRunRetentionJob>(builder.Configuration, TimeSpan.FromHours(1));
builder.Services.AddScheduledJob<SupportSessionLimitsJob>(builder.Configuration, TimeSpan.FromMinutes(1));
builder.Services.AddEmailSenders(builder.Configuration);
builder.Services.AddScheduledJob<EmailDeliveryJob>(builder.Configuration, TimeSpan.FromSeconds(15));
builder.Services.AddPaymentGateway(builder.Configuration, builder.Environment);
builder.Services.AddScheduledJob<UnpaidOrdersJob>(builder.Configuration, TimeSpan.FromMinutes(1));
builder.Services.AddBlobStore(builder.Configuration);
builder.Services.AddScheduledJob<UnusedImagesJob>(builder.Configuration, TimeSpan.FromHours(1));
builder.Services.AddScheduledJob<AuditChainVerificationJob>(builder.Configuration, TimeSpan.FromDays(1), runAtStart: true);
builder.Services.AddDemoTelemetry(builder.Configuration, "demo-worker")
    .WithTracing(tracing => tracing.AddSource(JobTelemetry.SourceName));

var host = builder.Build();

host.Run();
