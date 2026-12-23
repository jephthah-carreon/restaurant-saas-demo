using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Email;
using Demo.Platform.Idempotency;
using Demo.Platform.Identity;
using Demo.Platform.Messaging;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Messaging;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MessagingRetentionJobTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Old_handled_and_long_dead_messages_and_old_webhook_records_go_while_pending_and_recent_ones_stay()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        var now = _time.GetUtcNow().UtcDateTime;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.OutboxMessages.AddRange(
                Message("old.handled", now.AddDays(-8), processed: true),
                Message("recent.handled", now.AddDays(-6), processed: true),
                Message("old.pending", now.AddDays(-30), processed: false),
                Message("long.dead", now.AddDays(-31), processed: false, dead: true),
                Message("recent.dead", now.AddDays(-29), processed: false, dead: true));
            db.ProcessedWebhooks.AddRange(Webhook("evt_old", now.AddDays(-31)), Webhook("evt_recent", now.AddDays(-29)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            await new MessagingRetentionJob(db, _time, NullLogger<MessagingRetentionJob>.Instance)
                .RunAsync(TestContext.Current.CancellationToken);

            (await db.OutboxMessages.Select(message => message.MessageType).OrderBy(type => type).ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe(["old.pending", "recent.dead", "recent.handled"]);
            (await db.ProcessedWebhooks.Select(webhook => webhook.ExternalEventId).ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe(["evt_recent"]);
        }
    }

    [Fact]
    public async Task Emails_finished_a_week_ago_go_while_pending_and_recent_ones_stay()
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "retention");
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        var now = _time.GetUtcNow().UtcDateTime;
        await using (var scope = services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.OutgoingEmails.AddRange(
                Email("old-sent", now.AddDays(-8), EmailStatus.Sent),
                Email("old-failed", now.AddDays(-8), EmailStatus.Failed),
                Email("old-pending", now.AddDays(-8), EmailStatus.Pending),
                Email("recent-sent", now.AddDays(-6), EmailStatus.Sent));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            await new MessagingRetentionJob(db, _time, NullLogger<MessagingRetentionJob>.Instance)
                .RunAsync(TestContext.Current.CancellationToken);

            (await db.OutgoingEmails.IgnoreTenantFilter().Select(email => email.Subject).OrderBy(subject => subject)
                .ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe(["old-pending", "recent-sent"]);
        }
    }

    [Fact]
    public async Task Reset_links_go_a_day_after_they_expire()
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "retention-resets");
        var userId = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("reset"), null);
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        var now = _time.GetUtcNow().UtcDateTime;
        await using (var scope = services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.PasswordResets.AddRange(Reset(userId, tenant, now.AddDays(-2)), Reset(userId, tenant, now.AddHours(-1)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            await new MessagingRetentionJob(db, _time, NullLogger<MessagingRetentionJob>.Instance)
                .RunAsync(TestContext.Current.CancellationToken);

            (await db.PasswordResets.IgnoreTenantFilter().Select(reset => reset.ExpiresAtUtc)
                .ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe([now.AddHours(-1)]);
        }
    }

    [Fact]
    public async Task Idempotency_keys_go_once_their_answer_is_no_longer_given()
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "retention-keys");
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        var now = _time.GetUtcNow().UtcDateTime;
        await using (var scope = services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.IdempotencyKeys.AddRange(Key(now.AddHours(-25)), Key(now.AddHours(-23)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            await new MessagingRetentionJob(db, _time, NullLogger<MessagingRetentionJob>.Instance)
                .RunAsync(TestContext.Current.CancellationToken);

            (await db.IdempotencyKeys.IgnoreTenantFilter().Select(key => key.CreatedAtUtc).ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe([now.AddHours(-23)]);
        }
    }

    private static IdempotencyKey Key(DateTime at) =>
        new() { Key = Guid.NewGuid(), ClaimId = Guid.NewGuid(), RequestHash = new byte[32], CreatedAtUtc = at };

    private static PasswordReset Reset(Guid userId, Guid tenantId, DateTime expiresAt) => new()
    {
        Id = SequentialIds.New(),
        UserId = userId,
        TenantId = tenantId,
        TokenHash = AccountTokens.New().Hash,
        CreatedAtUtc = expiresAt - AccountTokens.PasswordResetLifetime,
        ExpiresAtUtc = expiresAt,
    };

    private static OutgoingEmail Email(string subject, DateTime at, EmailStatus status) => new()
    {
        Id = SequentialIds.New(),
        To = "owner@bean.test",
        Subject = subject,
        TextBody = "Body",
        CreatedAtUtc = at,
        NextAttemptAtUtc = at,
        Status = status,
    };

    private static OutboxMessage Message(string type, DateTime at, bool processed, bool dead = false) => new()
    {
        Id = SequentialIds.New(),
        MessageType = type,
        Payload = "{}",
        CreatedAtUtc = at,
        NextAttemptAtUtc = at,
        ProcessedAtUtc = processed ? at : null,
        DeadAtUtc = dead ? at : null,
    };

    private static ProcessedWebhook Webhook(string id, DateTime at) =>
        new() { Provider = "stripe-us", ExternalEventId = id, ReceivedAtUtc = at, PayloadHash = new byte[32] };
}
