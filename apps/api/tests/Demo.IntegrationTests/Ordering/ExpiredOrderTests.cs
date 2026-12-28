using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Payments;
using Demo.Features.Payments;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Checkout;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Ordering;

/// <summary>An order nobody pays for gives back what it held, and a payment is never lost to that (D9.4 (8)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class ExpiredOrderTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private readonly string _host = $"e-{Guid.NewGuid():N}.demo.localhost";
    private readonly ScriptedGateway _gateway = new();
    private Guid _tenant;
    private Guid _austin;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await AddTenantAsync("expired-orders", _host);
        _austin = await InTenantAsync(_tenant, db => db.Stores.Where(store => store.Slug == "austin").Select(store => store.Id).SingleAsync(Ct));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task An_order_unpaid_for_half_an_hour_expires_and_a_younger_one_waits()
    {
        var old = await AddAsync("pi_old", minutesAgo: 30);
        var young = await AddAsync("pi_young", minutesAgo: 29, number: 2);

        await RunJobAsync();
        await RunJobAsync();

        var expired = await OrderAsync(old);
        (expired.Status, expired.Payments[0].Status, expired.CheckoutKey).ShouldBe((OrderStatus.Expired, PaymentState.Cancelled, null));
        var step = expired.History.Single(row => row.To == OrderStatus.Expired);
        (step.From, step.ActorType, step.AtUtc).ShouldBe((OrderStatus.AwaitingPayment, ActorType.System, _now.UtcDateTime));
        (await OrderAsync(young)).Status.ShouldBe(OrderStatus.AwaitingPayment);
        _gateway.Calls.ShouldBe(["cancel pi_old"]);
        (await InTenantAsync(_tenant, db => db.OutboxMessages.CountAsync(message => message.TenantId == _tenant
            && message.MessageType == OrderChanged.MessageType && message.Payload.Contains(old.ToString()), Ct))).ShouldBe(2, "open pages hear of it: once new, once expired");
    }

    [Theory]
    [InlineData(10, 0, OrderStatus.Expired)]
    [InlineData(10, 1, OrderStatus.AwaitingPayment)]
    [InlineData(4, 0, OrderStatus.AwaitingPayment)]
    public async Task An_order_for_a_later_time_is_paid_before_it_or_never(int minutesAgo, int pickupIn, OrderStatus expected)
    {
        var id = await AddAsync("pi_1", minutesAgo, change: order => order.PickupAtUtc = _now.UtcDateTime.AddMinutes(pickupIn));

        await RunJobAsync();

        (await OrderAsync(id)).Status.ShouldBe(expected);
    }

    [Fact]
    public async Task An_expired_order_gives_back_its_pickup_time()
    {
        using var visitor = SignInRows.Browser(sql.Api, _host);
        var time = (await PickupTimesAsync())[^1];
        await AddAsync("pi_1", change: order => order.PickupAtUtc = time.UtcDateTime);
        (await PickupTimesAsync()).ShouldNotContain(time);

        await RunJobAsync();

        (await PickupTimesAsync()).ShouldContain(time);

        async Task<List<DateTimeOffset>> PickupTimesAsync() =>
            [.. (await visitor.GetFromJsonAsync<JsonElement>("/api/storefront/austin/checkout", Ct)).GetProperty("pickupTimes").EnumerateArray().Select(at => at.GetDateTimeOffset())];
    }

    [Fact]
    public async Task A_payment_that_went_through_makes_the_order_go_ahead_without_the_providers_message()
    {
        _gateway.Cancelling = PaymentState.Succeeded;
        var customer = await InTenantAsync(_tenant, async db =>
        {
            var row = db.Customers.Add(new() { Email = "late@example.com", Name = "Late", FirstOrderAtUtc = _now.UtcDateTime, LastOrderAtUtc = _now.UtcDateTime }).Entity;
            await db.SaveChangesAsync(Ct);
            return row.Id;
        });
        var id = await AddAsync("pi_1", change: order => (order.CustomerId, order.CustomerEmail) = (customer, "late@example.com"));

        await RunJobAsync();
        (await OrderAsync(id)).Status.ShouldBe(OrderStatus.Paid);
        await PaidAsync("pi_1");
        await RunJobAsync();

        var order = await OrderAsync(id);
        (order.Status, order.PaymentStatus, order.Payments[0].Status).ShouldBe((OrderStatus.Paid, PaymentStatus.Paid, PaymentState.Succeeded));
        order.History.Count(row => row.To == OrderStatus.Paid).ShouldBe(1);
        order.EmailTokenHash.ShouldNotBeNull("the customer got the email with the link");
        _gateway.Calls.ShouldBe(["cancel pi_1"]);
    }

    [Theory]
    [InlineData(2999, "USD")]
    [InlineData(3000, "AUD")]
    public async Task A_payment_of_another_amount_found_at_the_provider_is_set_aside(int minor, string currency)
    {
        (_gateway.Cancelling, _gateway.Received) = (PaymentState.Succeeded, Money.FromMinor(minor, currency));
        var id = await AddAsync("pi_1");

        await RunJobAsync();
        await RunJobAsync();

        var order = await OrderAsync(id);
        (order.Status, order.Payments[0].Status).ShouldBe((OrderStatus.AwaitingPayment, PaymentState.Mismatched));
        _gateway.Calls.ShouldBe(["cancel pi_1"]);
    }

    [Fact]
    public async Task A_payment_recorded_while_the_order_expires_wins()
    {
        var id = await AddAsync("pi_1", minutesAgo: 40);
        var next = await AddAsync("pi_2", number: 2);
        _gateway.WhileCancelling = () => PaidAsync("pi_1");

        await RunJobAsync();

        (await OrderAsync(id)).Status.ShouldBe(OrderStatus.Paid);
        (await OrderAsync(next)).Status.ShouldBe(OrderStatus.Expired);
    }

    [Fact]
    public async Task A_slow_payment_keeps_its_order_until_it_fails()
    {
        _gateway.Cancelling = PaymentState.Processing;
        var id = await AddAsync("pi_1", change: order => order.Payments[0].Status = PaymentState.Processing);

        await RunJobAsync();
        var waiting = await OrderAsync(id);
        (waiting.Status, waiting.Payments[0].Status).ShouldBe((OrderStatus.AwaitingPayment, PaymentState.Processing));

        // The message about its failure never came, so only asking again tells.
        _gateway.Cancelling = PaymentState.Cancelled;
        await RunJobAsync();
        (await OrderAsync(id)).Status.ShouldBe(OrderStatus.Expired);
    }

    [Fact]
    public async Task A_slow_payment_that_fails_during_the_run_does_not_hold_its_order_for_good()
    {
        _gateway.Cancelling = PaymentState.Processing;
        var id = await AddAsync("pi_1");
        _gateway.WhileCancelling = () => HappenedAsync(new PaymentDeclined("evt_declined", "pi_1", _tenant, id));

        await RunJobAsync();
        (await OrderAsync(id)).Payments[0].Status.ShouldBe(PaymentState.Pending);

        _gateway.Cancelling = PaymentState.Cancelled;
        await RunJobAsync();
        (await OrderAsync(id)).Status.ShouldBe(OrderStatus.Expired);
    }

    [Theory]
    [InlineData(PaymentProviders.Test, PaymentProviders.Stripe, OrderStatus.Expired)]
    [InlineData(PaymentProviders.Stripe, PaymentProviders.Test, OrderStatus.AwaitingPayment)]
    public async Task Another_providers_answer_never_ends_a_payment_that_can_hold_money(string took, string now, OrderStatus expected)
    {
        _gateway.Provider = now;
        var id = await AddAsync(null, change: order =>
        {
            order.Payments.Clear();
            order.Payments.Add(new() { Provider = took, ProviderPaymentId = "pi_1", AmountMinor = 3000 });
        });

        if (expected == OrderStatus.Expired)
        {
            await RunJobAsync();
        }
        else
        {
            await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync());
        }

        (await OrderAsync(id)).Status.ShouldBe(expected);
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_order_that_fails_in_an_unforeseen_way_holds_up_no_other()
    {
        var first = await AddAsync("pi_1", minutesAgo: 40);
        var second = await AddAsync("pi_2", number: 2);
        _gateway.WhileCancelling = () => throw new InvalidOperationException("Something nobody thought of.");

        await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync());

        ((await OrderAsync(first)).Status, (await OrderAsync(second)).Status).ShouldBe((OrderStatus.AwaitingPayment, OrderStatus.Expired));
    }

    [Theory]
    [InlineData(PaymentState.Mismatched)]
    [InlineData(PaymentState.Succeeded)]
    public async Task An_order_that_money_came_in_for_is_left_alone(PaymentState state)
    {
        var id = await AddAsync("pi_1", change: order => order.Payments[0].Status = state);

        await RunJobAsync();

        (await OrderAsync(id)).Status.ShouldBe(OrderStatus.AwaitingPayment);
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_replaced_payment_that_goes_back_by_itself_holds_up_nothing()
    {
        var id = await AddAsync("pi_1", change: order =>
        {
            order.Payments[0].Status = PaymentState.Unused;
            order.Payments.Add(new() { Provider = PaymentProviders.Test, ProviderPaymentId = "pi_2", AmountMinor = 2000 });
        });

        await RunJobAsync();

        var order = await OrderAsync(id);
        order.Status.ShouldBe(OrderStatus.Expired);
        order.Payments.Single(payment => payment.ProviderPaymentId == "pi_1").Status.ShouldBe(PaymentState.Unused);
        _gateway.Calls.ShouldBe(["cancel pi_2"]);
    }

    [Fact]
    public async Task An_order_whose_payment_never_started_expires_without_the_provider()
    {
        var id = await AddAsync(null);

        await RunJobAsync();

        (await OrderAsync(id)).Status.ShouldBe(OrderStatus.Expired);
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task One_order_that_the_provider_does_not_answer_for_holds_up_no_other_and_is_tried_again()
    {
        var other = await AddTenantAsync("expired-orders-other", "x" + _host);
        var first = await AddAsync("pi_1", minutesAgo: 40);
        var second = await AddAsync("pi_2", tenant: other);
        _gateway.CancelFailsOnce = PaymentFailure.Unknown;

        await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync());
        ((await OrderAsync(first)).Status, (await OrderAsync(second, other)).Status).ShouldBe((OrderStatus.AwaitingPayment, OrderStatus.Expired));

        await RunJobAsync();
        (await OrderAsync(first)).Status.ShouldBe(OrderStatus.Expired);
    }

    private async Task<Guid> AddTenantAsync(string slug, string host)
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, slug);
        await TenantRows.AddHostAsync(sql, tenant, host);
        await TenantRows.ProvisionMenuAsync(sql, tenant);
        await InTenantAsync(tenant, OrderableStore.AddAsync);
        await InTenantAsync(tenant, db =>
        {
            var side = db.ModifierGroups.Add(new() { Name = "Side" }).Entity;
            db.ModifierOptions.Add(new() { ModifierGroupId = side.Id, Name = "Onion rings" });
            return db.SaveChangesAsync(Ct);
        });
        return tenant;
    }

    private Task<Guid> AddAsync(string? providerId, int minutesAgo = 31, int number = 1, Action<Order>? change = null, Guid? tenant = null) =>
        InTenantAsync(tenant ?? _tenant, async db =>
        {
            var storeId = await db.Stores.Where(store => store.Slug == "austin").Select(store => store.Id).SingleAsync(Ct);
            var order = StaffOrderTests.NewOrder(storeId, await StaffOrderTests.MenuAsync(db), number, _now.UtcDateTime.AddMinutes(-minutesAgo));
            order.CheckoutKey = Guid.NewGuid();
            order.Payments.Add(new() { Provider = PaymentProviders.Test, ProviderPaymentId = providerId, AmountMinor = 3000 });
            change?.Invoke(order);
            db.Orders.Add(order);
            await db.SaveChangesAsync(Ct);
            return order.Id;
        });

    private Task<Order> OrderAsync(Guid id, Guid? tenant = null) => InTenantAsync(tenant ?? _tenant, db =>
        db.Orders.Include(order => order.Payments).Include(order => order.History).SingleAsync(order => order.Id == id, Ct));

    private Task PaidAsync(string providerId) =>
        HappenedAsync(new PaymentSucceeded("evt_paid", providerId, _tenant, Guid.NewGuid(), 3000, "USD", _now.UtcDateTime));

    private async Task HappenedAsync(PaymentEvent happened)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services.AddLogging().AddScoped<OrderEmails>().AddScoped<RefundSettling>().AddScoped<PaymentSettling>().AddScoped<PaymentEvents>());
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        await scope.ServiceProvider.GetRequiredService<PaymentEvents>()
            .HandleAsync(PaymentProviders.Test, PaymentProviders.Test, happened, ReadOnlyMemory<byte>.Empty, Ct);
    }

    private async Task RunJobAsync()
    {
        await using var services = sql.CreateServices(new FakeTimeProvider(_now), services =>
        {
            services.AddLogging();
            services.AddSingleton<IPaymentGateway>(_gateway);
            services.AddScoped<AuditContextHolder>();
            services.AddScoped<OrderEmails>();
            services.AddScoped<PaymentSettling>();
            services.AddScoped<UnpaidOrdersJob>();
        }, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System($"job:{nameof(UnpaidOrdersJob)}"));
        await scope.ServiceProvider.GetRequiredService<UnpaidOrdersJob>().RunAsync(Ct);
    }

    private async Task<T> InTenantAsync<T>(Guid tenant, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
