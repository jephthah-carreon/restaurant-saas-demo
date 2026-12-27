using Demo.Api.PlatformAuth;
using Demo.Api.RateLimiting;
using Demo.Data;
using Demo.Platform.Email;
using Demo.Platform.Jobs;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformHealth;

/// <summary>The admin app's Health page (D20.1): jobs, outbox, email, migrations, rate limits and backups in one read.</summary>
internal static class PlatformHealthEndpoints
{
    public const int MaxProblemRuns = 100;
    public const int MaxProblemRunsPerJob = 5;

    public static readonly TimeSpan ProblemRunsShown = TimeSpan.FromDays(7);

    public static readonly TimeSpan EmailWindow = TimeSpan.FromHours(24);

    private static readonly TimeSpan _lateGrace = TimeSpan.FromMinutes(1);

    public static void Map(RouteGroupBuilder platform) =>
        platform.MapGet("/health", GetAsync)
            .WithTags("Health")
            .RequirePlatformStaff()
            .WithSummary("How the platform is doing")
            .WithDescription("Each job's newest run and the recent ones that failed or were cut short, the outbox, email, migrations, "
                + "rate limits and backups. Demo admins don't get error texts.");

    /// <summary>Whether a job last started longer ago than two intervals and a minute.</summary>
    public static bool IsLate(DateTime lastStartUtc, int intervalSeconds, DateTime nowUtc) =>
        nowUtc - lastStartUtc > (2 * TimeSpan.FromSeconds(intervalSeconds)) + _lateGrace;

    private static async Task<Ok<PlatformHealthResponse>> GetAsync(
        DemoDbContext db,
        IOptions<RateLimitOptions> limits,
        RateLimitRejections rejections,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var showErrors = !PlatformSession.IsDemo(context.User);
        return TypedResults.Ok(new PlatformHealthResponse(
            AsInstant(now),
            await JobsAsync(db, now, cancellationToken),
            await ProblemRunsAsync(db, now, showErrors, cancellationToken),
            await OutboxAsync(db, now, cancellationToken),
            await EmailAsync(db, now, cancellationToken),
            await MigrationsAsync(db, cancellationToken),
            new RateLimitsResponse(rejections.Since, Limits(limits.Value, rejections)),
            BackupStatus.NotSetUp));
    }

    private static async Task<List<JobResponse>> JobsAsync(DemoDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        var newest = await db.JobRuns
            .Select(run => run.Job)
            .Distinct()
            .SelectMany(job => db.JobRuns.Where(run => run.Job == job).OrderByDescending(run => run.StartedAtUtc).ThenByDescending(run => run.Id).Take(1))
            .ToListAsync(cancellationToken);
        return [.. newest
            .OrderBy(run => run.Job, StringComparer.Ordinal)
            .Select(run => new JobResponse(
                run.Job,
                run.Status,
                AsInstant(run.StartedAtUtc),
                run.EndedAtUtc is { } ended ? AsInstant(ended) : null,
                run.IntervalSeconds,
                IsLate(run.StartedAtUtc, run.IntervalSeconds, now)))];
    }

    private static async Task<List<ProblemRunResponse>> ProblemRunsAsync(
        DemoDbContext db, DateTime now, bool showErrors, CancellationToken cancellationToken)
    {
        var since = now - ProblemRunsShown;
        var problems = db.JobRuns.Where(run => (run.Status == JobRunStatus.Failed || run.Status == JobRunStatus.Stopped) && run.StartedAtUtc >= since);
        // A job that keeps failing doesn't push the others off the list.
        var runs = await problems
            .Select(run => run.Job)
            .Distinct()
            .SelectMany(job => problems.Where(run => run.Job == job).OrderByDescending(run => run.StartedAtUtc).ThenByDescending(run => run.Id).Take(MaxProblemRunsPerJob))
            .OrderByDescending(run => run.StartedAtUtc).ThenByDescending(run => run.Id)
            .Take(MaxProblemRuns)
            .ToListAsync(cancellationToken);
        return [.. runs.Select(run => new ProblemRunResponse(
            run.Id, run.Job, run.Status, AsInstant(run.StartedAtUtc), showErrors ? run.Error : null))];
    }

    private static async Task<OutboxHealthResponse> OutboxAsync(DemoDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        var pending = db.OutboxMessages.Where(message => message.ProcessedAtUtc == null && message.DeadAtUtc == null);
        var oldest = await pending.MinAsync(message => (DateTime?)message.CreatedAtUtc, cancellationToken);
        return new OutboxHealthResponse(
            await pending.CountAsync(cancellationToken),
            oldest is { } created ? Math.Max(0, (int)(now - created).TotalSeconds) : 0,
            await db.OutboxMessages.CountAsync(message => message.DeadAtUtc != null, cancellationToken));
    }

    private static async Task<EmailHealthResponse> EmailAsync(DemoDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        var since = now - EmailWindow;
        var counts = await db.Database.SqlQuery<EmailCount>(
            $"""
            SELECT [Status], COUNT(*) AS [Count] FROM ops.OutgoingEmailState
            WHERE [Status] = {nameof(EmailStatus.Pending)} OR [CreatedAtUtc] >= {since}
            GROUP BY [Status]
            """)
            .ToDictionaryAsync(row => row.Status, row => row.Count, cancellationToken);
        return new EmailHealthResponse(
            counts.GetValueOrDefault(nameof(EmailStatus.Pending)),
            counts.GetValueOrDefault(nameof(EmailStatus.Sent)),
            counts.GetValueOrDefault(nameof(EmailStatus.Failed)));
    }

    private static async Task<MigrationsHealthResponse> MigrationsAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        return new MigrationsHealthResponse(applied.Count, applied.LastOrDefault(), [.. db.Database.GetMigrations().Except(applied, StringComparer.Ordinal)]);
    }

    private static RateLimitResponse[] Limits(RateLimitOptions limits, RateLimitRejections rejections) =>
    [
        new(RateLimits.AppWide, limits.PerIpPerMinute, null, rejections.Of(RateLimits.AppWide)),
        new(RateLimits.SignIn, limits.SignInPerIpPerMinute, null, rejections.Of(RateLimits.SignIn)),
        new(RateLimits.DemoSignIn, limits.DemoSignInPerIpPerMinute, limits.DemoSignInPerIpPerHour, rejections.Of(RateLimits.DemoSignIn)),
        new(RateLimits.DemoAdmin, null, limits.DemoAdminPerIpPerHour, rejections.Of(RateLimits.DemoAdmin)),
        new(RateLimits.VisitorRestaurants, null, null, rejections.Of(RateLimits.VisitorRestaurants), PerDay: limits.VisitorRestaurantsPerIpPerDay),
        new(RateLimits.Uploads, limits.UploadsPerIpPerMinute, null, rejections.Of(RateLimits.Uploads)),
        new(RateLimits.Quotes, limits.QuotesPerIpPerMinute, null, rejections.Of(RateLimits.Quotes)),
        new(RateLimits.Checkout, limits.CheckoutPerIpPerMinute, limits.CheckoutPerIpPerHour, rejections.Of(RateLimits.Checkout)),
        new(RateLimits.Refunds, limits.RefundsPerIpPerMinute, null, rejections.Of(RateLimits.Refunds)),
        new(RateLimits.LiveConnections, null, null, rejections.Of(RateLimits.LiveConnections), limits.LiveConnectionsPerIp),
    ];

    private static DateTimeOffset AsInstant(DateTime utc) => new(utc, TimeSpan.Zero);

    private sealed record EmailCount(string Status, int Count);
}

/// <summary>Whether backups run.</summary>
public enum BackupStatus
{
    NotSetUp = 0,
}

/// <summary>How the platform is doing.</summary>
/// <param name="CheckedAt">When these numbers were read.</param>
/// <param name="Jobs">Each job's newest run, by name.</param>
/// <param name="ProblemRuns">Runs of the last 7 days that failed or were cut short, newest first, at most 5 of each job and 100 in all.</param>
/// <param name="Outbox">Messages waiting to be handled.</param>
/// <param name="Email">Queued email, across tenants.</param>
/// <param name="Migrations">Which database migrations are in.</param>
/// <param name="RateLimits">The limits and how often each refused a request.</param>
/// <param name="Backups">Whether backups run.</param>
public sealed record PlatformHealthResponse(
    DateTimeOffset CheckedAt,
    IReadOnlyList<JobResponse> Jobs,
    IReadOnlyList<ProblemRunResponse> ProblemRuns,
    OutboxHealthResponse Outbox,
    EmailHealthResponse Email,
    MigrationsHealthResponse Migrations,
    RateLimitsResponse RateLimits,
    BackupStatus Backups);

/// <summary>A job's newest run.</summary>
/// <param name="Job">The job's name.</param>
/// <param name="Status">How the run went, or that it is still running.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="EndedAt">When it ended, if known.</param>
/// <param name="IntervalSeconds">How often the job runs.</param>
/// <param name="Late">Whether the next run should have started by now.</param>
public sealed record JobResponse(
    string Job, JobRunStatus Status, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int IntervalSeconds, bool Late);

/// <summary>A run that failed or was cut short.</summary>
/// <param name="Id">The run.</param>
/// <param name="Job">The job's name.</param>
/// <param name="Status">Failed, or stopped: the worker stopped first, or the end couldn't be recorded.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="Error">What went wrong; null for demo admins and stopped runs.</param>
public sealed record ProblemRunResponse(Guid Id, string Job, JobRunStatus Status, DateTimeOffset StartedAt, string? Error);

/// <summary>The outbox.</summary>
/// <param name="Pending">Messages not handled yet.</param>
/// <param name="LagSeconds">The age of the oldest one; 0 when none wait.</param>
/// <param name="Dead">Messages given up on.</param>
public sealed record OutboxHealthResponse(int Pending, int LagSeconds, int Dead);

/// <summary>Email across tenants.</summary>
/// <param name="Pending">Emails waiting to be sent.</param>
/// <param name="Sent">Emails queued in the last 24 hours that were sent.</param>
/// <param name="Failed">Emails queued in the last 24 hours that were given up on.</param>
public sealed record EmailHealthResponse(int Pending, int Sent, int Failed);

/// <summary>Database migrations.</summary>
/// <param name="Applied">How many are in.</param>
/// <param name="Latest">The newest one that is in.</param>
/// <param name="Pending">Those this API version knows that aren't in.</param>
public sealed record MigrationsHealthResponse(int Applied, string? Latest, IReadOnlyList<string> Pending);

/// <summary>The rate limits.</summary>
/// <param name="CountedSince">When this API instance started counting refused requests.</param>
/// <param name="Limits">Each limit.</param>
public sealed record RateLimitsResponse(DateTimeOffset CountedSince, IReadOnlyList<RateLimitResponse> Limits);

/// <summary>A limit on requests from one client address.</summary>
/// <param name="Limit">The limit's name.</param>
/// <param name="PerMinute">Requests allowed each minute, if it has a limit per minute.</param>
/// <param name="PerHour">Requests allowed each hour, if it has a limit per hour.</param>
/// <param name="Rejected">How many requests it refused.</param>
/// <param name="AtOnce">How many may be open at the same time, if that is what it limits.</param>
/// <param name="PerDay">How many are allowed each day, if it has a limit per day.</param>
public sealed record RateLimitResponse(string Limit, int? PerMinute, int? PerHour, long Rejected, int? AtOnce = null, int? PerDay = null);
