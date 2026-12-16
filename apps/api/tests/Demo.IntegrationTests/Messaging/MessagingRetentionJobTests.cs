using Demo.Data;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Messaging;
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
    public async Task Old_handled_messages_and_old_webhook_records_go_while_pending_and_recent_ones_stay()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        var now = _time.GetUtcNow().UtcDateTime;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.OutboxMessages.AddRange(
                Message("old.handled", now.AddDays(-8), processed: true),
                Message("recent.handled", now.AddDays(-6), processed: true),
                Message("old.pending", now.AddDays(-30), processed: false));
            db.ProcessedWebhooks.AddRange(Webhook("evt_old", now.AddDays(-31)), Webhook("evt_recent", now.AddDays(-29)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            await new MessagingRetentionJob(db, _time, NullLogger<MessagingRetentionJob>.Instance)
                .RunAsync(TestContext.Current.CancellationToken);

            (await db.OutboxMessages.Select(message => message.MessageType).OrderBy(type => type).ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe(["old.pending", "recent.handled"]);
            (await db.ProcessedWebhooks.Select(webhook => webhook.ExternalEventId).ToListAsync(TestContext.Current.CancellationToken))
                .ShouldBe(["evt_recent"]);
        }
    }

    private static OutboxMessage Message(string type, DateTime at, bool processed) => new()
    {
        Id = SequentialIds.New(),
        MessageType = type,
        Payload = "{}",
        CreatedAtUtc = at,
        NextAttemptAtUtc = at,
        ProcessedAtUtc = processed ? at : null,
    };

    private static ProcessedWebhook Webhook(string id, DateTime at) =>
        new() { Provider = "stripe-us", ExternalEventId = id, ReceivedAtUtc = at, PayloadHash = new byte[32] };
}
