using System.Collections.Concurrent;
using Demo.Data;
using Demo.Data.Messaging;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Messaging;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Messaging;

/// <summary>D11.1, D25.2 (3): outbox messages commit with the change they announce, and the dispatcher hands them on.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class OutboxTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));
    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "outbox");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_message_is_saved_in_the_same_save_as_the_change()
    {
        await using var services = Services();
        var storeId = await InTenantAsync(services, async scope =>
        {
            var store = NewStore("boston");
            scope.GetRequiredService<DemoDbContext>().Stores.Add(store);
            scope.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(store.Id));
            await scope.GetRequiredService<DemoDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
            return store.Id;
        });

        var message = (await MessagesAsync(services)).Where(row => row.MessageType == StoreOpened.MessageType).ShouldHaveSingleItem();
        message.TenantId.ShouldBe(_tenant);
        message.Payload.ShouldBe($$"""{"storeId":"{{storeId}}"}""");
        message.NextAttemptAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task A_rolled_back_change_leaves_no_message()
    {
        await using var services = Services();
        await InTenantAsync(services, async scope =>
        {
            var db = scope.GetRequiredService<DemoDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var store = NewStore("denver");
            db.Stores.Add(store);
            scope.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(store.Id));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
            return 0;
        });

        (await MessagesAsync(services)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_save_that_fails_keeps_no_message()
    {
        await using var services = Services();
        await InTenantAsync(services, async scope =>
        {
            var db = scope.GetRequiredService<DemoDbContext>();
            db.Stores.Add(NewStore("erie"));
            db.Stores.Add(NewStore("erie"));
            scope.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(Guid.NewGuid()));
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
            return 0;
        });

        (await MessagesAsync(services)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_processor_runs_the_handler_in_the_messages_tenant_and_marks_it_done()
    {
        await using var services = Services();
        await EnqueueAsync(services, new StoreOpened(Guid.NewGuid()));

        (await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken)).ShouldBe(1);

        var handled = services.GetRequiredService<Handled>();
        handled.Calls.ShouldHaveSingleItem().Tenant.ShouldBe(_tenant);
        handled.Calls.Single().Actor.ShouldBe($"outbox:{StoreOpened.MessageType}");
        var message = (await MessagesAsync(services)).Single();
        message.ProcessedAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
        message.Attempts.ShouldBe(0);

        (await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        handled.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_failing_handler_is_retried_later_and_given_up_on_after_the_last_attempt()
    {
        await using var services = Services();
        services.GetRequiredService<Handled>().FailWith = "Hub unavailable";
        await EnqueueAsync(services, new StoreOpened(Guid.NewGuid()));

        await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken);

        var message = (await MessagesAsync(services)).Single();
        message.Attempts.ShouldBe(1);
        message.LastError.ShouldBe("InvalidOperationException: Hub unavailable");
        message.NextAttemptAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime.AddSeconds(2));
        message.ProcessedAtUtc.ShouldBeNull();
        (await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken)).ShouldBe(0, "not due yet");

        for (var attempt = 2; attempt <= OutboxProcessor.MaxAttempts; attempt++)
        {
            _time.Advance(TimeSpan.FromMinutes(15));
            (await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        }

        message = (await MessagesAsync(services)).Single();
        message.Attempts.ShouldBe(OutboxProcessor.MaxAttempts);
        message.DeadAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
        _time.Advance(TimeSpan.FromHours(1));
        (await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task A_message_with_no_handler_fails_without_stopping_the_others()
    {
        await using var services = Services();
        await InTenantAsync(services, async scope =>
        {
            var db = scope.GetRequiredService<DemoDbContext>();
            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = SequentialIds.New(),
                TenantId = _tenant,
                MessageType = "nobody.listens",
                Payload = "{}",
                CreatedAtUtc = _time.GetUtcNow().UtcDateTime,
                NextAttemptAtUtc = _time.GetUtcNow().UtcDateTime,
            });
            scope.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(Guid.NewGuid()));
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        (await Processor(services).ProcessDueAsync(TestContext.Current.CancellationToken)).ShouldBe(2);

        var messages = await MessagesAsync(services);
        messages.Single(row => row.MessageType == "nobody.listens").LastError.ShouldNotBeNull().ShouldContain("No handler");
        messages.Single(row => row.MessageType == StoreOpened.MessageType).ProcessedAtUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_save_with_a_message_wakes_the_dispatcher_once_it_is_committed_also_by_the_caller()
    {
        await using var services = Services();
        var signal = services.GetRequiredService<OutboxSignal>();

        await InTenantAsync(services, async scope =>
        {
            var db = scope.GetRequiredService<DemoDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var store = NewStore("albany");
            db.Stores.Add(store);
            scope.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(store.Id));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            (await signal.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).ShouldBeFalse("not committed yet");
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
            (await signal.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).ShouldBeTrue();
            return 0;
        });

        await InTenantAsync(services, async scope =>
        {
            var db = scope.GetRequiredService<DemoDbContext>();
            var store = NewStore("austin");
            db.Stores.Add(store);
            scope.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(store.Id));
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        (await InTenantAsync(services, scope => scope.GetRequiredService<DemoDbContext>().AuditLog
            .CountAsync(entry => entry.EntityType == nameof(Store), TestContext.Current.CancellationToken)))
            .ShouldBe(2, "the audit chain's own transaction ran, and the signal still saw the save commit");
        (await signal.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await signal.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken)).ShouldBeFalse("one wake-up per signal");
    }

    [Fact]
    public async Task The_api_dispatcher_hands_on_a_committed_message()
    {
        var handled = new Handled();
        await using var api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton(handled);
            services.AddOutboxHandler<StoreOpened, StoreOpenedHandler>();
            services.AddHostedService<OutboxDispatcher>();
        }));
        _ = api.Services;
        await using (var scope = api.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
            scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("test"));
            scope.ServiceProvider.GetRequiredService<IOutbox>().Enqueue(new StoreOpened(Guid.NewGuid()));
            await scope.ServiceProvider.GetRequiredService<DemoDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var call = await handled.First.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        call.Tenant.ShouldBe(_tenant);
    }

    private ServiceProvider Services() => sql.CreateServices(_time, services =>
    {
        services.AddScoped<AuditContextHolder>();
        services.AddSingleton<Handled>();
        services.AddOutboxHandler<StoreOpened, StoreOpenedHandler>();
        services.AddSingleton<OutboxProcessor>();
        services.AddLogging();
    }, login: DbLogin.TenantApi);

    private static OutboxProcessor Processor(IServiceProvider services) => services.GetRequiredService<OutboxProcessor>();

    private static Store NewStore(string slug) => new() { Id = SequentialIds.New(), Name = slug, Slug = slug, TimeZone = "UTC", TaxMarket = Market.US };

    private Task<int> EnqueueAsync(IServiceProvider services, StoreOpened message) => InTenantAsync(services, scope =>
    {
        scope.GetRequiredService<IOutbox>().Enqueue(message);
        return scope.GetRequiredService<DemoDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
    });

    private async Task<T> InTenantAsync<T>(IServiceProvider services, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("test"));
        return await work(scope.ServiceProvider);
    }

    private static async Task<List<OutboxMessage>> MessagesAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().OutboxMessages.AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    public sealed record StoreOpened(Guid StoreId) : IOutboxMessage
    {
        public static string MessageType => "test.store_opened";
    }

    public sealed record HandledCall(Guid? Tenant, string? Actor, Guid StoreId);

    public sealed class Handled
    {
        public ConcurrentQueue<HandledCall> Calls { get; } = new();

        public TaskCompletionSource<HandledCall> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? FailWith { get; set; }
    }

    private sealed class StoreOpenedHandler(Handled handled, ITenantContext tenant, AuditContextHolder audit) : IOutboxHandler<StoreOpened>
    {
        public Task HandleAsync(StoreOpened message, CancellationToken cancellationToken)
        {
            if (handled.FailWith is { } error)
            {
                throw new InvalidOperationException(error);
            }

            var call = new HandledCall(tenant.TenantId, audit.Current?.ActorName, message.StoreId);
            handled.Calls.Enqueue(call);
            handled.First.TrySetResult(call);
            return Task.CompletedTask;
        }
    }
}
