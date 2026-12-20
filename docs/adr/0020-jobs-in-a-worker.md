# ADR-0020: Background jobs as plain classes, run by a worker container

- **Status:** Accepted (supersedes [ADR-0009](0009-jobs-in-the-api-host.md))
- **Date:** 2026-12-06
- **References:** D3.2, D19.1

## Context

The demo needs scheduled background work: refreshing report summaries and a nightly repair, resetting the public demo, cleaning up visitor tenants and identities, expiring support sessions, and nightly backups ([ADR-0016](0016-hosting.md)). Running these inside the API ([ADR-0009](0009-jobs-in-the-api-host.md)) lets heavy jobs slow requests, lets a deploy kill a job halfway, and runs every job once per API instance. The host was also still open: a VPS or Azure.

## Decision

**Jobs are plain classes with no hosting code**, and a separate worker runs them on a schedule.

- `Demo.Jobs` holds the jobs. Each implements `IJob` (`Task RunAsync(CancellationToken)`) and knows nothing about timers or hosts.
- `Demo.Worker` is a .NET worker container. Each job gets one `BackgroundService` with a `PeriodicTimer` driven by `TimeProvider`; the interval comes from configuration (`Jobs:Heartbeat:Interval` for `HeartbeatJob`).
- **No overlap:** before each run, the worker takes a SQL Server application lock (`sp_getapplock`, session-owned, timeout 0) named after the job. If another run holds it, this run is skipped and logged. The lock lives in `Demo.Data` (`SqlAppLock`).
- Each run is an OpenTelemetry span. Each run also writes a `JobRun` row (job, start, end, status, interval, error) for the admin app's health page, and later for the job-freshness check in `/health/ready`. Jobs log how many rows they touched; the row doesn't repeat it. A row that can't be written is logged and never stops the job.
- **The outbox dispatcher stays in the API.** It reads events saved with each business change (the outbox) and pushes them to browsers over SignalR, the realtime connection the API holds. Running it anywhere else would need a backplane, a shared message bus between SignalR servers.
- **No job framework in v1.** Revisit Hangfire if one-off retried jobs appear, Quartz.NET if schedules multiply.

M0 ships the worker with one `HeartbeatJob` that only logs, to prove the scheduling, the lock and the telemetry end to end.

## Options considered

- **Worker container (chosen).** Isolated from requests, deployed on its own, safe when the API scales out. On the VPS ([ADR-0016](0016-hosting.md)) it costs no more than its memory.
- **Jobs inside the API ([ADR-0009](0009-jobs-in-the-api-host.md)).** One deployable fewer, but with the costs listed above.
- **Timer-triggered Azure Functions.** The natural host on Azure, and the reason the jobs have no hosting code: the same classes can run there. Watch the run-time limits for long jobs such as a demo reset.
- **A job framework (Hangfire, Quartz.NET).** Retries, dashboards and cron syntax, at the cost of extra tables and a dependency. Not needed for a few fixed schedules.

## Trade-offs

- One more container to build, deploy and monitor.
- The application lock depends on SQL Server; another database would need another lock.
- A skipped run waits a full interval for its next turn. That's fine for summaries and clean-ups, which catch up on the next run.

## Consequences

- Heavy jobs don't slow requests, and a deploy of the API doesn't kill a running job.
- Jobs can be unit-tested as plain classes; the scheduling and the lock are tested once, for every job (`ScheduledJobServiceTests`, `SqlAppLockTests`).
- Moving to Azure means writing thin Function wrappers around the same classes, with the same lock.
