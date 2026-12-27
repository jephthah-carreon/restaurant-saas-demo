using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.PlatformHealth;
using Demo.Data;
using Demo.Data.JobRuns;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Email;
using Demo.Platform.Jobs;
using Demo.Platform.Messaging;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformHealth;

/// <summary>The Health page (D20.1): job runs as the worker's login writes them, read across tenants by platform staff.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformHealthTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/platform/health";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private ServiceProvider _worker = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder
            .UseSetting("Demo:Enabled", "true")
            .UseSetting("RateLimits:SignInPerIpPerMinute", "2")
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _worker = sql.CreateServices(_time, login: DbLogin.Jobs);
        var email = SignInRows.NewEmail("staff");
        var staff = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, staff);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _worker.DisposeAsync();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task A_job_that_keeps_failing_does_not_hide_another_jobs_failure()
    {
        await AddRunsAsync(
        [
            Run("Daily", days: 1, JobRunStatus.Failed),
            .. Enumerable.Range(1, PlatformHealthEndpoints.MaxProblemRuns + 5).Select(run => Run("Frequent", days: run / 1000.0, JobRunStatus.Failed)),
        ]);

        var jobs = (await HealthAsync()).GetProperty("problemRuns").EnumerateArray().Select(run => run.GetProperty("job").GetString()).ToList();

        jobs.ShouldBe([.. Enumerable.Repeat("Frequent", PlatformHealthEndpoints.MaxProblemRunsPerJob), "Daily"]);
    }

    [Fact]
    public async Task Several_jobs_that_keep_failing_do_not_hide_another_jobs_failure()
    {
        await AddRunsAsync(
        [
            Run("Daily", days: 1, JobRunStatus.Failed),
            .. Enumerable.Range(0, 60).Select(run => Run($"Frequent{run % 6}", days: (run + 1) / 1000.0, JobRunStatus.Failed)),
        ]);

        (await HealthAsync()).GetProperty("problemRuns").EnumerateArray().Select(run => run.GetProperty("job").GetString()).ShouldContain("Daily");
    }

    [Fact]
    public async Task Each_job_shows_its_newest_run_and_whether_the_next_is_late()
    {
        await RunAsync("EmailDeliveryJob", TimeSpan.FromSeconds(15), JobRunStatus.Failed, "SmtpException: no server");
        await RunAsync("AuditChainVerificationJob", TimeSpan.FromDays(1), JobRunStatus.Succeeded);
        _time.Advance(TimeSpan.FromSeconds(15));
        await RunAsync("EmailDeliveryJob", TimeSpan.FromSeconds(15), JobRunStatus.Succeeded);

        var fresh = await HealthAsync();
        _time.Advance(TimeSpan.FromMinutes(2));
        var later = await HealthAsync();

        Jobs(fresh).ShouldBe([("AuditChainVerificationJob", "succeeded", false), ("EmailDeliveryJob", "succeeded", false)]);
        Jobs(later).ShouldBe([("AuditChainVerificationJob", "succeeded", false), ("EmailDeliveryJob", "succeeded", true)]);
        fresh.GetProperty("jobs")[1].GetProperty("intervalSeconds").GetInt32().ShouldBe(15);
        fresh.GetProperty("jobs")[1].GetProperty("endedAt").GetDateTimeOffset().ShouldBe(_time.GetUtcNow().AddMinutes(-2), TimeSpan.FromSeconds(1));
        var problem = fresh.GetProperty("problemRuns").EnumerateArray().ShouldHaveSingleItem();
        problem.GetProperty("status").GetString().ShouldBe("failed");
        problem.GetProperty("error").GetString().ShouldBe("SmtpException: no server");
    }

    [Fact]
    public async Task A_run_cut_short_by_a_crash_is_stopped_when_the_job_next_runs()
    {
        await Log().StartAsync("HeartbeatJob", TimeSpan.FromMinutes(1), Token);
        await Log().StartAsync("OtherJob", TimeSpan.FromMinutes(1), Token);
        _time.Advance(TimeSpan.FromMinutes(1));
        await RunAsync("HeartbeatJob", TimeSpan.FromMinutes(1), JobRunStatus.Succeeded);

        var health = await HealthAsync();

        Jobs(health).ShouldBe([("HeartbeatJob", "succeeded", false), ("OtherJob", "running", false)]);
        var cut = health.GetProperty("problemRuns").EnumerateArray().ShouldHaveSingleItem();
        cut.GetProperty("job").GetString().ShouldBe("HeartbeatJob");
        cut.GetProperty("status").GetString().ShouldBe("stopped");
    }

    [Fact]
    public async Task A_long_error_is_cut_to_fit()
    {
        await RunAsync("HeartbeatJob", TimeSpan.FromMinutes(1), JobRunStatus.Failed, new string('x', 5000));

        (await HealthAsync()).GetProperty("problemRuns")[0].GetProperty("error").GetString()!.Length.ShouldBe(JobRun.MaxErrorLength);
    }

    [Fact]
    public async Task Old_runs_are_deleted_but_a_daily_jobs_last_success_stays()
    {
        await AddRunsAsync(
            Run("Frequent", days: 2, JobRunStatus.Succeeded),
            Run("Frequent", days: 3, JobRunStatus.Failed),
            Run("Frequent", days: 0.5, JobRunStatus.Succeeded),
            Run("Daily", days: 2, JobRunStatus.Succeeded),
            Run("Retired", days: 31, JobRunStatus.Failed));

        await using var scope = _worker.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await new JobRunRetentionJob(db, _time, NullLogger<JobRunRetentionJob>.Instance).RunAsync(Token);

        (await db.JobRuns.OrderBy(run => run.Job).ThenBy(run => run.StartedAtUtc).Select(run => run.Job + " " + run.Status).ToListAsync(Token))
            .ShouldBe(["Daily Succeeded", "Frequent Failed", "Frequent Succeeded"]);
    }

    [Fact]
    public async Task The_outbox_and_email_of_every_tenant_are_counted()
    {
        await using (var scope = _worker.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.OutboxMessages.AddRange(Message(90), Message(30), Message(500, processed: true), Message(900, dead: true));
            await db.SaveChangesAsync(Token);
        }

        await AddEmailsAsync("one", (EmailStatus.Pending, 48), (EmailStatus.Sent, 1));
        await AddEmailsAsync("two", (EmailStatus.Sent, 2), (EmailStatus.Failed, 3), (EmailStatus.Sent, 25));

        var health = await HealthAsync();

        var outbox = health.GetProperty("outbox");
        outbox.GetProperty("pending").GetInt32().ShouldBe(2);
        outbox.GetProperty("lagSeconds").GetInt32().ShouldBe(90);
        outbox.GetProperty("dead").GetInt32().ShouldBe(1);
        var email = health.GetProperty("email");
        email.GetProperty("pending").GetInt32().ShouldBe(1);
        email.GetProperty("sent").GetInt32().ShouldBe(2);
        email.GetProperty("failed").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Migrations_rate_limits_and_backups_are_reported()
    {
        using var visitor = PlatformRows.Browser(_api);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            (await PlatformRows.SignInAsync(visitor, "nobody@example.test", _password)).Dispose();
        }

        var health = await HealthAsync();

        var migrations = health.GetProperty("migrations");
        migrations.GetProperty("applied").GetInt32().ShouldBeGreaterThan(10);
        migrations.GetProperty("latest").GetString().ShouldNotBeNullOrEmpty();
        migrations.GetProperty("pending").GetArrayLength().ShouldBe(0);
        var limits = health.GetProperty("rateLimits").GetProperty("limits").EnumerateArray()
            .ToDictionary(limit => limit.GetProperty("limit").GetString()!);
        limits.Keys.ShouldBe(["app-wide", "sign-in", "demo-sign-in", "demo-admin", "visitor-restaurants", "uploads", "quotes", "checkout", "refunds", "live-connections"]);
        limits["sign-in"].GetProperty("perMinute").GetInt32().ShouldBe(2);
        limits["sign-in"].GetProperty("rejected").GetInt32().ShouldBeGreaterThanOrEqualTo(2);
        limits["app-wide"].GetProperty("rejected").GetInt32().ShouldBe(0);
        health.GetProperty("backups").GetString().ShouldBe("notSetUp");
    }

    [Fact]
    public async Task Refusals_are_counted_since_the_api_started()
    {
        var started = _time.GetUtcNow();
        _time.Advance(TimeSpan.FromMinutes(3));

        var health = await HealthAsync();

        health.GetProperty("rateLimits").GetProperty("countedSince").GetDateTimeOffset().ShouldBeLessThanOrEqualTo(started);
    }

    [Fact]
    public async Task A_request_over_the_app_wide_limit_is_counted_there_even_at_sign_in()
    {
        await using var api = _api.WithWebHostBuilder(builder => builder.UseSetting("RateLimits:PerIpPerMinute", "2"));
        using var visitor = PlatformRows.Browser(api);

        // The first post also fetches the antiforgery token, which uses a request.
        (await visitor.PostAsJsonAsync("/api/platform/auth/sign-in", new { }, Token)).Dispose();
        using var refused = await visitor.PostAsJsonAsync("/api/platform/auth/sign-in", new { }, Token);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var rejections = api.Services.GetRequiredService<Demo.Api.RateLimiting.RateLimitRejections>();
        rejections.Of("app-wide").ShouldBe(1);
        rejections.Of("sign-in").ShouldBe(0);
    }

    [Fact]
    public async Task Demo_admins_see_that_a_run_failed_but_not_why_and_visitors_see_nothing()
    {
        await RunAsync("HeartbeatJob", TimeSpan.FromMinutes(1), JobRunStatus.Failed, "SqlException: server name");
        using var demo = PlatformRows.Browser(_api);
        (await demo.PostAsync("/api/platform/auth/demo", null, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var visitor = PlatformRows.Browser(_api);

        var problem = (await HealthAsync(demo)).GetProperty("problemRuns").EnumerateArray().ShouldHaveSingleItem();
        using var refused = await visitor.GetAsync(Path, Token);

        problem.GetProperty("status").GetString().ShouldBe("failed");
        problem.GetProperty("error").ValueKind.ShouldBe(JsonValueKind.Null);
        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static List<(string?, string?, bool)> Jobs(JsonElement health) =>
        [.. health.GetProperty("jobs").EnumerateArray().Select(job => (
            job.GetProperty("job").GetString(), job.GetProperty("status").GetString(), job.GetProperty("late").GetBoolean()))];

    private async Task<JsonElement> HealthAsync(HttpClient? browser = null)
    {
        using var response = await (browser ?? _admin).GetAsync(Path, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private JobRunLog Log() => new(_worker.GetRequiredService<IServiceScopeFactory>(), _time);

    private async Task RunAsync(string job, TimeSpan interval, JobRunStatus status, string? error = null)
    {
        var run = await Log().StartAsync(job, interval, Token);
        await Log().EndAsync(run, status, error);
    }

    private JobRun Run(string job, double days, JobRunStatus status) =>
        new() { Id = Guid.NewGuid(), Job = job, StartedAtUtc = Now.AddDays(-days), IntervalSeconds = 60, Status = status };

    private async Task AddRunsAsync(params JobRun[] runs)
    {
        await using var scope = _worker.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.JobRuns.AddRange(runs);
        await db.SaveChangesAsync(Token);
    }

    private OutboxMessage Message(int ageSeconds, bool processed = false, bool dead = false) => new()
    {
        Id = Guid.NewGuid(),
        MessageType = "test.message",
        Payload = "{}",
        CreatedAtUtc = Now.AddSeconds(-ageSeconds),
        NextAttemptAtUtc = Now.AddDays(1),
        ProcessedAtUtc = processed ? Now : null,
        DeadAtUtc = dead ? Now : null,
    };

    private async Task AddEmailsAsync(string slug, params (EmailStatus Status, int AgeHours)[] emails)
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, $"health-{slug}");
        await using var scope = _worker.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.OutgoingEmails.AddRange(emails.Select(email => new OutgoingEmail
        {
            Id = Guid.NewGuid(),
            To = "person@example.test",
            Subject = "Subject",
            TextBody = "Body",
            CreatedAtUtc = Now.AddHours(-email.AgeHours),
            NextAttemptAtUtc = Now.AddDays(1),
            Status = email.Status,
        }));
        await db.SaveChangesAsync(Token);
    }
}
