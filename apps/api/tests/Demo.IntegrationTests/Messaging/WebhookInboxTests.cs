using System.Security.Cryptography;
using System.Text;
using Demo.Data;
using Demo.Data.Messaging;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Messaging;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Messaging;

/// <summary>D25.2 (3): a handled webhook event is recorded by (Provider, ExternalEventId), so a redelivery is skipped.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class WebhookInboxTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly byte[] _payload = Encoding.UTF8.GetBytes("""{"id":"evt_1","type":"payment_intent.succeeded"}""");

    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "hooks");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_recorded_event_is_seen_with_its_receipt_time_and_payload_hash()
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await InScopeAsync(services, async (db, inbox) =>
        {
            (await inbox.SeenAsync("stripe-us", "evt_1", TestContext.Current.CancellationToken)).ShouldBeFalse();
            inbox.Record("stripe-us", "evt_1", _payload);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        await InScopeAsync(services, async (db, inbox) =>
        {
            (await inbox.SeenAsync("stripe-us", "evt_1", TestContext.Current.CancellationToken)).ShouldBeTrue();
            (await inbox.SeenAsync("stripe-au", "evt_1", TestContext.Current.CancellationToken)).ShouldBeFalse("keyed by provider too");
            var row = await db.ProcessedWebhooks.SingleAsync(TestContext.Current.CancellationToken);
            row.PayloadHash.ShouldBe(SHA256.HashData(_payload));
            row.ReceivedAtUtc.ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-1));
        });
    }

    [Fact]
    public async Task A_second_delivery_of_the_same_event_fails_its_save_and_keeps_none_of_its_effects()
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await InScopeAsync(services, async (db, inbox) =>
        {
            inbox.Record("stripe-us", "evt_1", _payload);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        await InScopeAsync(services, async (db, inbox) =>
        {
            db.Stores.Add(new Store { Id = SequentialIds.New(), Name = "Second", Slug = "second", TimeZone = "UTC", TaxMarket = Market.US });
            inbox.Record("stripe-us", "evt_1", _payload);
            var failure = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
            WebhookInbox.IsDuplicate(failure).ShouldBeTrue();
        });

        await InScopeAsync(services, async (db, _) =>
            (await db.Stores.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(0));
    }

    [Fact]
    public async Task A_clash_on_another_unique_key_in_the_same_save_is_not_a_duplicate_delivery()
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await InScopeAsync(services, async (db, inbox) =>
        {
            db.Stores.Add(new Store { Id = SequentialIds.New(), Name = "First", Slug = "same", TimeZone = "UTC", TaxMarket = Market.US });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        await InScopeAsync(services, async (db, inbox) =>
        {
            db.Stores.Add(new Store { Id = SequentialIds.New(), Name = "Second", Slug = "same", TimeZone = "UTC", TaxMarket = Market.US });
            inbox.Record("stripe-us", "evt_2", _payload);
            var failure = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
            WebhookInbox.IsDuplicate(failure).ShouldBeFalse();
        });
    }

    [Theory]
    [InlineData("", "evt_1")]
    [InlineData("stripe-us", " ")]
    public async Task An_event_without_a_provider_or_id_is_refused(string provider, string eventId)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await InScopeAsync(services, (_, inbox) =>
        {
            Should.Throw<ArgumentException>(() => inbox.Record(provider, eventId, _payload));
            return Task.CompletedTask;
        });
    }

    private async Task InScopeAsync(IServiceProvider services, Func<DemoDbContext, IWebhookInbox, Task> work)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>(), scope.ServiceProvider.GetRequiredService<IWebhookInbox>());
    }
}
