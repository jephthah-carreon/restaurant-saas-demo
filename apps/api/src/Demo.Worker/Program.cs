using Demo.Data.Locking;
using Demo.Jobs;
using Demo.Platform.Telemetry;
using Demo.Worker.Scheduling;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Demo")
    ?? throw new InvalidOperationException("ConnectionStrings:Demo is not set.");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAppLock>(new SqlAppLock(connectionString));
builder.Services.AddScheduledJob<HeartbeatJob>(builder.Configuration, TimeSpan.FromMinutes(1));
builder.Services.AddDemoTelemetry(builder.Configuration, "demo-worker")
    .WithTracing(tracing => tracing.AddSource(JobTelemetry.SourceName));

var host = builder.Build();

host.Run();
