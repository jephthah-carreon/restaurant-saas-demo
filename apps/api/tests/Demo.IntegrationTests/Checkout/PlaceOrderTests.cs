using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Customers;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Checkout;

/// <summary>Placing an order and starting its payment (D10.3 (3), (7)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlaceOrderTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const long BurgerTotal = 1678;

    /// <summary>One burger with 10% off, and its tax.</summary>
    private const long Discounted = 1510;

    private readonly string _host = $"o-{Guid.NewGuid():N}.demo.localhost";
    private readonly ScriptedGateway _gateway = new();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _burger;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "orders");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<IPaymentGateway>(_gateway)));
        _visitor = SignInRows.Browser(_api, _host);
    }

    public async ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task An_order_keeps_the_surcharge_of_its_day()
    {
        await InTenantAsync(async db =>
        {
            var settings = await db.StorePaymentSettings.AsTracking().SingleAsync(Ct);
            (settings.SurchargeName, settings.SurchargePercent, settings.SurchargeOnSundays) = ("Every day surcharge", 10, true);
            // The store's midday is the server's date.
            settings.SurchargeDates = [DateOnly.FromDateTime(DateTime.UtcNow)];
            return await db.SaveChangesAsync(Ct);
        });

        using var before = await PlaceAsync(Order());
        using var response = await PlaceAsync(Order(total: 1846));

        (await before.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("checkout.total_changed");
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var line = await InTenantAsync(db => db.Set<OrderLine>().SingleAsync(row => row.Kind == OrderLineKind.Surcharge, Ct));
        (line.Name, line.TotalMinor).ShouldBe(("Every day surcharge (10%)", 155));
    }

    [Fact]
    public async Task An_order_keeps_its_promo_code_and_uses_it_once()
    {
        var code = await AddCodeAsync(maxUses: 1);

        using var response = await PlaceAsync(Order(total: Discounted, promoCode: "spring"));

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        _gateway.Calls.ShouldBe([$"start {Discounted} USD"]);
        var discount = await InTenantAsync(db => db.Set<OrderDiscount>().SingleAsync(Ct));
        (discount.Kind, discount.Code, discount.PromoCodeId, discount.AmountMinor).ShouldBe((OrderDiscountKind.PromoCode, "SPRING", code, 155));
        using var again = await PlaceAsync(Order(total: Discounted, promoCode: "SPRING"));
        var quote = (await ProblemAsync(again, "checkout.not_orderable")).GetProperty("quote");
        quote.GetProperty("promo").GetProperty("problem").GetString().ShouldBe("usedUp");
    }

    [Fact]
    public async Task Customers_after_the_last_use_at_the_same_moment_never_share_it()
    {
        // Orders of one store take turns anyway; those of two stores don't.
        await InTenantAsync(OrderableStore.AddTwinAsync);
        await AddCodeAsync(maxUses: 2);
        // Makes the customer, whose lock would keep the others in line too.
        using var known = await PlaceAsync(Order());
        known.StatusCode.ShouldBe(HttpStatusCode.Created);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(index =>
            PlaceAsync(Order(total: Discounted, promoCode: "SPRING"), store: index % 2 == 0 ? OrderableStore.Slug : OrderableStore.TwinSlug)));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(2);
        foreach (var refused in responses.Where(response => response.StatusCode != HttpStatusCode.Created))
        {
            await ProblemAsync(refused, "checkout.not_orderable");
        }

        (await OrdersAsync()).Count.ShouldBe(3);
        Array.ForEach(responses, response => response.Dispose());
    }

    [Fact]
    public async Task An_order_waits_its_turn_for_the_code_and_then_looks_at_it_again()
    {
        var code = await AddCodeAsync(maxUses: null);
        using var warmUp = await PlaceAsync(new { });
        var placing = await InTenantAsync(async db =>
        {
            await using var turn = await db.Database.BeginTransactionAsync(Ct);
            await db.LockUntilCommitAsync($"promo-code:{code}", Ct);
            var waiting = PlaceAsync(Order(total: Discounted, promoCode: "SPRING"));
            (await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(3), Ct))).ShouldNotBe(waiting);
            var row = await db.PromoCodes.AsTracking().SingleAsync(Ct);
            row.ArchivedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(Ct);
            await turn.CommitAsync(Ct);
            return waiting;
        });

        using var refused = await placing;

        var problem = await ProblemAsync(refused, "checkout.not_orderable");
        problem.GetProperty("quote").GetProperty("promo").GetProperty("problem").GetString().ShouldBe("notFound");
        (await OrdersAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_discount_that_changed_while_an_order_waited_for_its_turn_is_shown_first()
    {
        var code = await AddCodeAsync(maxUses: null);
        using var warmUp = await PlaceAsync(new { });
        var placing = await InTenantAsync(async db =>
        {
            await using var turn = await db.Database.BeginTransactionAsync(Ct);
            await db.LockUntilCommitAsync($"promo-code:{code}", Ct);
            var waiting = PlaceAsync(Order(total: Discounted, promoCode: "SPRING"));
            (await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(3), Ct))).ShouldNotBe(waiting);
            (await db.PromoCodes.AsTracking().SingleAsync(Ct)).Percent = 20;
            await db.SaveChangesAsync(Ct);
            await turn.CommitAsync(Ct);
            return waiting;
        });

        using var refused = await placing;

        await ProblemAsync(refused, "checkout.total_changed");
        (await OrdersAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_order_whose_answer_was_lost_keeps_its_use_for_the_same_attempt()
    {
        await AddCodeAsync(maxUses: 1);
        var key = Guid.NewGuid();
        using var lost = await PlaceAsync(Order(total: Discounted, promoCode: "SPRING"), key: key);

        (await PromoProblemAsync(attempt: key)).ShouldBeNull("the customer's own order holds it");
        (await PromoProblemAsync(attempt: Guid.NewGuid())).ShouldBe("usedUp");
    }

    [Fact]
    public async Task An_order_that_replaces_another_takes_over_its_use_of_the_code()
    {
        await AddCodeAsync(maxUses: 1);
        using var first = await PlaceAsync(Order(total: Discounted, promoCode: "SPRING"));
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();

        (await PromoProblemAsync()).ShouldBe("usedUp");
        (await PromoProblemAsync(replaces: token)).ShouldBeNull("the customer's own order holds it");
        using var second = await PlaceAsync(Order(quantity: 2, total: 3020, promoCode: "SPRING", replaces: token));

        second.StatusCode.ShouldBe(HttpStatusCode.Created, await second.Content.ReadAsStringAsync(Ct));
        (await OrdersAsync()).Select(order => order.Status).ShouldBe([OrderStatus.Cancelled, OrderStatus.AwaitingPayment]);
    }

    [Fact]
    public async Task A_changed_order_takes_the_place_of_one_whose_answer_was_lost()
    {
        await AddCodeAsync(maxUses: 1);
        var lost = Guid.NewGuid();
        (await PlaceAsync(Order(total: Discounted, promoCode: "SPRING"), lost)).Dispose();

        using var stranger = await PlaceAsync(Order(quantity: 2, total: 3020, promoCode: "SPRING", replacesAttempt: Guid.NewGuid()));
        using var second = await PlaceAsync(Order(quantity: 2, total: 3020, promoCode: "SPRING", replacesAttempt: lost));

        stranger.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        second.StatusCode.ShouldBe(HttpStatusCode.Created, await second.Content.ReadAsStringAsync(Ct));
        (await OrdersAsync()).Select(order => order.Status).ShouldBe([OrderStatus.Cancelled, OrderStatus.AwaitingPayment]);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Expired)]
    public async Task An_unpaid_order_that_ends_gives_its_use_back(OrderStatus end)
    {
        await AddCodeAsync(maxUses: 1);
        using var first = await PlaceAsync(Order(total: Discounted, promoCode: "SPRING"));
        await InTenantAsync(async db =>
        {
            var order = await db.Orders.AsTracking().Include(row => row.Payments).SingleAsync(Ct);
            if (end == OrderStatus.Cancelled)
            {
                order.CancelUnpaid(DateTime.UtcNow, ActorType.System);
            }
            else
            {
                order.ExpireUnpaid(DateTime.UtcNow);
            }

            return await db.SaveChangesAsync(Ct);
        });

        using var next = await PlaceAsync(Order(total: Discounted, promoCode: "SPRING"));

        next.StatusCode.ShouldBe(HttpStatusCode.Created, await next.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_order_waits_for_its_payment_and_keeps_what_was_ordered()
    {
        using var response = await PlaceAsync(Order(instructions: "  No onions "));

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var placed = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        placed.GetProperty("number").GetInt32().ShouldBe(1);
        placed.GetProperty("total").GetProperty("amount").GetInt64().ShouldBe(BurgerTotal);
        var payment = placed.GetProperty("payment");
        (payment.GetProperty("provider").GetString(), payment.GetProperty("clientSecret").GetString(), payment.GetProperty("publicKey").GetString())
            .ShouldBe(("test", "secret", "public"));

        var order = (await OrdersAsync()).ShouldHaveSingleItem();
        (order.Status, order.PaymentStatus, order.Source, order.Type, order.TotalMinor).ShouldBe(
            (OrderStatus.AwaitingPayment, PaymentStatus.Unpaid, OrderSource.Web, OrderType.Pickup, BurgerTotal));
        (order.CustomerName, order.CustomerEmail, order.CustomerPhone, order.Instructions).ShouldBe(("Ana Reyes", "ana@example.test", "(312) 555-0101", "No onions"));
        order.PickupAtUtc.ShouldBeNull();
        var row = order.Payments.ShouldHaveSingleItem();
        (row.Provider, row.ProviderPaymentId, row.AmountMinor, row.Status).ShouldBe(("test", $"pi_{row.Id:N}", BurgerTotal, PaymentState.Pending));
        order.TrackingTokenHash.ShouldBe(AccountTokens.Hash(placed.GetProperty("token").GetString()!));
        _gateway.Calls.ShouldBe([$"start {BurgerTotal} USD"]);
    }

    [Fact]
    public async Task The_same_request_again_orders_once()
    {
        var key = Guid.NewGuid();
        using var first = await PlaceAsync(Order(), key);
        using var again = await PlaceAsync(Order(), key);

        (await again.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));
        (await OrdersAsync()).Count.ShouldBe(1);
        _gateway.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_key_whose_first_order_was_left_unfinished_never_leaves_two()
    {
        var key = Guid.NewGuid();
        using var first = await PlaceAsync(Order(), key);
        await using (var connection = await sql.OpenAsync())
        {
            // As after a crash, once the held key is let go.
            await using var command = connection.CreateCommand();
            command.CommandText = "EXEC sp_set_session_context N'TenantId', @tenant; DELETE ops.IdempotencyKey";
            command.Parameters.AddWithValue("@tenant", _tenant);
            await command.ExecuteNonQueryAsync(Ct);
        }

        using var again = await PlaceAsync(Order(), key);

        again.StatusCode.ShouldBe(HttpStatusCode.Created, await again.Content.ReadAsStringAsync(Ct));
        (await OrdersAsync()).Select(order => order.Status).ShouldBe([OrderStatus.Cancelled, OrderStatus.AwaitingPayment]);
    }

    [Fact]
    public async Task A_customer_is_matched_by_email_and_counts_no_order_until_it_is_paid()
    {
        using var first = await PlaceAsync(Order());
        using var second = await PlaceAsync(Order(contact: new { name = "Someone Else", email = "ANA@example.test ", phone = "1" }));

        second.StatusCode.ShouldBe(HttpStatusCode.Created, await second.Content.ReadAsStringAsync(Ct));
        var customer = (await InTenantAsync(db => db.Customers.ToListAsync(Ct))).ShouldHaveSingleItem();
        (customer.Name, customer.OrderCount, customer.MarketingConsent).ShouldBe(("Ana Reyes", 0, false));
        (await OrdersAsync()).ShouldAllBe(order => order.CustomerId == customer.Id);
    }

    [Fact]
    public async Task An_order_placed_while_its_customer_is_erased_waits_and_makes_them_a_new_customer()
    {
        using var first = await PlaceAsync(Order());
        var (second, waited) = await InTenantAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            var customer = await db.Customers.AsTracking().SingleAsync(Ct);
            await db.LockUntilCommitAsync(CustomerErasing.LockName(customer.Id), Ct);
            var placing = PlaceAsync(Order());
            var waited = await Task.WhenAny(placing, Task.Delay(TimeSpan.FromSeconds(2), Ct)) != placing;
            customer.Erase(DateTime.UtcNow);
            await db.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
            return (await placing, waited);
        });

        using var response = second;
        waited.ShouldBeTrue();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var customers = await InTenantAsync(db => db.Customers.ToListAsync(Ct));
        customers.Count.ShouldBe(2);
        customers.Count(customer => customer is { ErasedAtUtc: not null, Email: null, Name: null }).ShouldBe(1);
        customers.Count(customer => customer is { ErasedAtUtc: null, Name: "Ana Reyes" }).ShouldBe(1);
    }

    [Fact]
    public async Task A_delivery_order_keeps_its_address()
    {
        var address = new { line1 = "1 Main St", line2 = "Flat 2", city = "Austin", region = "TX", postalCode = "78701" };
        using var response = await PlaceAsync(Order("delivery", total: 2218, address: address));

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var order = (await OrdersAsync()).ShouldHaveSingleItem();
        (order.AddressLine1, order.AddressLine2, order.AddressCity, order.AddressRegion, order.AddressPostalCode)
            .ShouldBe(("1 Main St", "Flat 2", "Austin", "TX", "78701"));
    }

    [Fact]
    public async Task Another_total_than_the_customer_saw_is_answered_with_a_new_quote_and_charges_nothing()
    {
        using var response = await PlaceAsync(Order(total: BurgerTotal - 1));

        var problem = await ProblemAsync(response, "checkout.total_changed");
        problem.GetProperty("quote").GetProperty("total").GetProperty("amount").GetInt64().ShouldBe(BurgerTotal);
        await NothingHappenedAsync();
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("soldOut")]
    [InlineData("typeOff")]
    public async Task What_the_store_cant_make_now_is_refused_with_the_quote_that_says_why(string why)
    {
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.Select(row => row.Id).SingleAsync(Ct);
            switch (why)
            {
                case "closed":
                    db.StoreOpeningPeriods.RemoveRange(await db.StoreOpeningPeriods.AsTracking().ToListAsync(Ct));
                    break;
                case "soldOut":
                    db.StoreSoldOuts.Add(new StoreSoldOut { StoreId = store, MenuItemId = _burger });
                    break;
                default:
                    var settings = await db.StoreOrderingSettings.AsTracking().SingleAsync(Ct);
                    (settings.WebPickup, settings.WebScheduledPickup) = (false, false);
                    break;
            }

            return await db.SaveChangesAsync(Ct);
        });

        using var response = await PlaceAsync(Order());

        var problem = await ProblemAsync(response, "checkout.not_orderable");
        problem.GetProperty("quote").GetProperty("canBePlaced").GetBoolean().ShouldBeFalse();
        await NothingHappenedAsync();
    }

    [Fact]
    public async Task A_pickup_time_is_held_and_a_full_or_made_up_one_is_refused()
    {
        var time = (await PickupTimesAsync())[2];
        using var first = await PlaceAsync(Order(pickupAt: time));
        first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(Ct));
        (await OrdersAsync()).ShouldHaveSingleItem().PickupAtUtc.ShouldBe(time.UtcDateTime);
        (await PickupTimesAsync()).ShouldNotContain(time);

        using var full = await PlaceAsync(Order(pickupAt: time));
        using var madeUp = await PlaceAsync(Order(pickupAt: time.AddMinutes(1)));
        using var past = await PlaceAsync(Order(pickupAt: time.AddDays(-1)));

        await ProblemAsync(full, "checkout.pickup_time_gone");
        await ProblemAsync(madeUp, "checkout.pickup_time_gone");
        await ProblemAsync(past, "checkout.pickup_time_gone");
        (await OrdersAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Customers_after_the_last_place_at_the_same_moment_never_share_it()
    {
        var time = (await PickupTimesAsync())[2];
        using var warmUp = await PlaceAsync(new { });

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PlaceAsync(Order(pickupAt: time))));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var refused in responses.Where(response => response.StatusCode != HttpStatusCode.Created))
        {
            await ProblemAsync(refused, "checkout.pickup_time_gone");
        }

        (await OrdersAsync()).Count.ShouldBe(1);
        Array.ForEach(responses, response => response.Dispose());
    }

    [Fact]
    public async Task Paying_for_a_changed_cart_cancels_the_earlier_order_and_gives_back_its_pickup_time()
    {
        var time = (await PickupTimesAsync())[2];
        using var first = await PlaceAsync(Order(pickupAt: time));
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();

        using var second = await PlaceAsync(Order(quantity: 2, total: 3356, pickupAt: time, replaces: token));

        second.StatusCode.ShouldBe(HttpStatusCode.Created, await second.Content.ReadAsStringAsync(Ct));
        var orders = await OrdersAsync();
        orders.Select(order => (order.Number, order.Status)).ShouldBe([(1, OrderStatus.Cancelled), (2, OrderStatus.AwaitingPayment)]);
        var earlier = orders[0].Payments.ShouldHaveSingleItem();
        earlier.Status.ShouldBe(PaymentState.Cancelled);
        orders[0].History.OrderBy(change => change.AtUtc).Select(change => (change.From, change.To, change.ActorType)).ShouldBe(
            [((OrderStatus?)null, OrderStatus.AwaitingPayment, ActorType.Customer), (OrderStatus.AwaitingPayment, OrderStatus.Cancelled, ActorType.Customer)]);
        _gateway.Calls.ShouldBe([$"start {BurgerTotal} USD", $"cancel {earlier.ProviderPaymentId}", "start 3356 USD"]);
    }

    [Fact]
    public async Task A_held_pickup_time_the_store_no_longer_offers_is_refused_before_anything_is_cancelled()
    {
        var time = (await PickupTimesAsync())[2];
        using var first = await PlaceAsync(Order(pickupAt: time));
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
        await InTenantAsync(async db =>
        {
            (await db.StoreOrderingSettings.AsTracking().SingleAsync(Ct)).PrepMinutes = StoreOrderingSettings.MaxPrepMinutes;
            return await db.SaveChangesAsync(Ct);
        });

        using var second = await PlaceAsync(Order(quantity: 2, total: 3356, pickupAt: time, replaces: token));

        await ProblemAsync(second, "checkout.pickup_time_gone");
        (await OrdersAsync()).ShouldHaveSingleItem().Status.ShouldBe(OrderStatus.AwaitingPayment);
        _gateway.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_order_replaced_twice_at_the_same_moment_leaves_one_to_pay()
    {
        using var first = await PlaceAsync(Order());
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PlaceAsync(Order(replaces: token))));

        var orders = await OrdersAsync();
        orders[0].Status.ShouldBe(OrderStatus.Cancelled);
        orders.Count(order => order.Status == OrderStatus.AwaitingPayment).ShouldBe(responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.Created || response.StatusCode == HttpStatusCode.Conflict);
        Array.ForEach(responses, response => response.Dispose());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.45, 49)]
    public async Task An_order_too_small_for_a_card_is_refused_before_anything_is_cancelled(decimal price, long total)
    {
        using var first = await PlaceAsync(Order());
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
        await InTenantAsync(async db =>
        {
            (await db.MenuItems.AsTracking().SingleAsync(Ct)).BasePrice = price;
            return await db.SaveChangesAsync(Ct);
        });

        using var free = await PlaceAsync(Order(total: total, replaces: token));

        await ProblemAsync(free, "checkout.total_too_small");
        (await OrdersAsync()).ShouldHaveSingleItem().Status.ShouldBe(OrderStatus.AwaitingPayment);
    }

    [Fact]
    public async Task A_refused_order_leaves_the_earlier_one_as_it_was()
    {
        using var first = await PlaceAsync(Order());
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();

        using var changed = await PlaceAsync(Order(total: 1, replaces: token));
        using var noTime = await PlaceAsync(Order(pickupAt: DateTimeOffset.UtcNow.AddYears(1), replaces: token));

        await ProblemAsync(changed, "checkout.total_changed");
        await ProblemAsync(noTime, "checkout.pickup_time_gone");
        (await OrdersAsync()).ShouldHaveSingleItem().Status.ShouldBe(OrderStatus.AwaitingPayment);
        _gateway.Calls.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(PaymentState.Succeeded)]
    [InlineData(PaymentState.Processing)]
    public async Task An_earlier_order_that_is_being_paid_is_never_replaced(PaymentState state)
    {
        using var first = await PlaceAsync(Order());
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
        _gateway.Cancelling = state;

        using var second = await PlaceAsync(Order(replaces: token));

        await ProblemAsync(second, "checkout.already_paid");
        (await OrdersAsync()).ShouldHaveSingleItem().Status.ShouldBe(OrderStatus.AwaitingPayment);
    }

    [Theory]
    [InlineData(PaymentFailure.Unknown, HttpStatusCode.ServiceUnavailable, "checkout.payment_unavailable")]
    [InlineData(PaymentFailure.NotSetUp, HttpStatusCode.ServiceUnavailable, "checkout.payment_unavailable")]
    [InlineData(PaymentFailure.AmountTooSmall, HttpStatusCode.Conflict, "checkout.total_too_small")]
    public async Task An_order_whose_payment_cant_start_holds_nothing(PaymentFailure reason, HttpStatusCode status, string code)
    {
        var time = (await PickupTimesAsync())[2];
        var key = Guid.NewGuid();
        _gateway.StartFails = reason;
        using var failed = await PlaceAsync(Order(pickupAt: time), key);
        _gateway.StartFails = null;
        using var again = await PlaceAsync(Order(pickupAt: time), key);

        await ProblemAsync(failed, code, status);
        again.StatusCode.ShouldBe(HttpStatusCode.Created, await again.Content.ReadAsStringAsync(Ct));
        var orders = await OrdersAsync();
        orders.Select(order => order.Status).ShouldBe([OrderStatus.Cancelled, OrderStatus.AwaitingPayment]);
        orders[0].Payments.ShouldHaveSingleItem().Status.ShouldBe(PaymentState.Cancelled);
    }

    [Fact]
    public async Task An_order_cancelled_while_its_payment_starts_cant_be_paid()
    {
        _gateway.WhileStarting = () => InTenantAsync(async db =>
        {
            var order = await db.Orders.AsTracking().Include(row => row.Payments).SingleAsync(Ct);
            order.CancelUnpaid(DateTime.UtcNow, ActorType.System);
            return await db.SaveChangesAsync(Ct);
        });

        using var response = await PlaceAsync(Order());

        await ProblemAsync(response, "request.conflict");
        var order = (await OrdersAsync()).ShouldHaveSingleItem();
        order.Status.ShouldBe(OrderStatus.Cancelled);
        _gateway.Calls[^1].ShouldBe($"cancel pi_{order.Payments[0].Id:N}");
    }

    [Fact]
    public async Task Another_restaurants_order_is_never_touched_by_its_token()
    {
        using var first = await PlaceAsync(Order());
        var token = (await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
        var other = await TenantRows.AddPlacedTenantAsync(sql, "orders-other");
        await TenantRows.AddHostAsync(sql, other, "x" + _host);
        await TenantRows.ProvisionMenuAsync(sql, other);
        var (mine, burger) = (_tenant, _burger);
        _tenant = other;
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        using var elsewhere = SignInRows.Browser(_api, "x" + _host);

        using var there = await PlaceAsync(Order(replaces: token), browser: elsewhere);

        there.StatusCode.ShouldBe(HttpStatusCode.Created, await there.Content.ReadAsStringAsync(Ct));
        (_tenant, _burger) = (mine, burger);
        (await OrdersAsync()).ShouldHaveSingleItem().Status.ShouldBe(OrderStatus.AwaitingPayment);
    }

    [Fact]
    public async Task Wrong_details_are_refused_by_field()
    {
        var longText = new string('x', 501);

        (await ErrorFieldsAsync(new { })).ShouldBe(["Cart", "Total", "Contact"], ignoreOrder: true);
        (await ErrorFieldsAsync(new { cart = new { }, total = Usd(1), contact = new { } })).ShouldBe(["Contact.Name", "Contact.Email", "Contact.Phone"], ignoreOrder: true);
        (await ErrorFieldsAsync(new { cart = new { }, total = Usd(1), contact = new { name = "A", email = "a@example.test", phone = "1" } }))
            .ShouldBe(["Cart.OrderType", "Cart.Lines"], ignoreOrder: true);
        (await ErrorFieldsAsync(Order(contact: new { name = " ", email = "not-an-email", phone = longText }, instructions: longText)))
            .ShouldBe(["Contact.Name", "Contact.Email", "Contact.Phone", "Instructions"], ignoreOrder: true);
        (await ErrorFieldsAsync(Order(contact: new { name = "Ana", email = "Ana <ana@example.test>", phone = "1" }))).ShouldBe(["Contact.Email"]);
        (await ErrorFieldsAsync(Order("delivery"))).ShouldBe(["Address"]);
        (await ErrorFieldsAsync(Order("delivery", address: new { line1 = longText, line2 = longText, city = "", region = longText, postalCode = longText })))
            .ShouldBe(["Address.Line1", "Address.Line2", "Address.City", "Address.Region", "Address.PostalCode"], ignoreOrder: true);
        (await ErrorFieldsAsync(Order("delivery", pickupAt: DateTimeOffset.UtcNow, address: new { line1 = "1", city = "c", region = "r", postalCode = "p" })))
            .ShouldBe(["PickupAt"]);
        (await ErrorFieldsAsync(Order(contact: new { name = "A\nB", email = "a@example.test", phone = "1\u0000" }, instructions: "a\u0007")))
            .ShouldBe(["Contact.Name", "Contact.Phone", "Instructions"], ignoreOrder: true);
        (await ErrorFieldsAsync(Order("dineIn"))).ShouldBe(["Cart.OrderType"]);
        (await ErrorFieldsAsync(Order(currency: "AUD"))).ShouldBe(["Total"]);
    }

    [Fact]
    public async Task A_store_that_takes_no_orders_and_a_request_without_a_key_are_refused()
    {
        using var nowhere = await PlaceAsync(Order(), store: "nowhere");
        using var keyless = await _visitor.PostAsJsonAsync("/api/storefront/austin/orders", Order(), Ct);

        await ProblemResponse.ShouldBeAsync(nowhere, HttpStatusCode.NotFound, "request.not_found");
        await ProblemResponse.ShouldBeAsync(keyless, HttpStatusCode.BadRequest, "idempotency.key_required");
    }

    [Fact]
    public async Task The_payment_form_is_told_whether_the_store_takes_wallets()
    {
        (await OptionsAsync()).GetProperty("payment").GetProperty("wallets").GetBoolean().ShouldBeTrue();
        await InTenantAsync(async db =>
        {
            (await db.StorePaymentSettings.AsTracking().SingleAsync(Ct)).WebWallets = false;
            return await db.SaveChangesAsync(Ct);
        });

        (await OptionsAsync()).GetProperty("payment").GetProperty("wallets").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_shared_restaurant_takes_only_the_made_up_details_it_offers()
    {
        var own = await OptionsAsync();
        own.GetProperty("sample").ValueKind.ShouldBe(JsonValueKind.Null);
        own.GetProperty("takesOwnDetails").GetBoolean().ShouldBeTrue();
        (own.GetProperty("payment").GetProperty("provider").GetString(), own.GetProperty("payment").GetProperty("publicKey").GetString()).ShouldBe(("test", "public"));
        await TenantRows.MarkSeededAsync(sql, _tenant);
        var options = await OptionsAsync();
        options.GetProperty("takesOwnDetails").GetBoolean().ShouldBeFalse();
        var sample = options.GetProperty("sample");
        var contact = sample.GetProperty("contact");
        var note = options.GetProperty("instructions")[0].GetString();
        contact.GetProperty("email").GetString()!.ShouldEndWith("@example.test");

        using var real = await PlaceAsync(Order());
        using var ownNote = await PlaceAsync(Order(contact: contact, instructions: "Call me"));
        using var ownAddress = await PlaceAsync(Order("delivery", total: 2218, contact: contact, address: new { line1 = "1 Real St", city = "c", region = "r", postalCode = "p" }));
        using var offered = await PlaceAsync(Order("delivery", total: 2218, contact: contact, instructions: note, address: sample.GetProperty("address")));

        foreach (var refused in new[] { real, ownNote, ownAddress })
        {
            await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, "demo.action_blocked");
        }

        offered.StatusCode.ShouldBe(HttpStatusCode.Created, await offered.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_demo_offers_made_up_details_to_a_restaurant_that_takes_any()
    {
        await using var demo = _api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        using var visitor = SignInRows.Browser(demo, _host);

        var options = await visitor.GetFromJsonAsync<JsonElement>("/api/storefront/austin/checkout", Ct);

        options.GetProperty("sample").GetProperty("contact").GetProperty("email").GetString()!.ShouldEndWith("@example.test");
        options.GetProperty("takesOwnDetails").GetBoolean().ShouldBeTrue();
        options.GetProperty("instructions").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private Task<Guid> AddCodeAsync(int? maxUses) => InTenantAsync(async db =>
    {
        var code = db.PromoCodes.Add(new() { Code = "SPRING", Percent = 10, Currency = "USD", MaxUses = maxUses }).Entity;
        await db.SaveChangesAsync(Ct);
        return code.Id;
    });

    /// <summary>What a quote for one burger says about the code.</summary>
    private async Task<string?> PromoProblemAsync(string? replaces = null, Guid? attempt = null)
    {
        using var response = await _visitor.PostAsJsonAsync("/api/storefront/austin/quote", new
        {
            orderType = "pickup",
            lines = new[] { new { menuItemId = _burger, quantity = 1 } },
            promoCode = "SPRING",
            replaces,
            attempt,
        }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("promo").GetProperty("problem").GetString();
    }

    private static object Usd(long minor, string currency = "USD") => new { amount = minor, currency };

    private object Order(
        string type = "pickup",
        int quantity = 1,
        long total = BurgerTotal,
        string currency = "USD",
        object? contact = null,
        object? address = null,
        string? instructions = null,
        DateTimeOffset? pickupAt = null,
        string? replaces = null,
        string? promoCode = null,
        Guid? replacesAttempt = null) => new
        {
            cart = new { orderType = type, lines = new[] { new { menuItemId = _burger, quantity, optionIds = Array.Empty<Guid>() } }, promoCode },
            total = Usd(total, currency),
            contact = contact ?? new { name = "Ana Reyes", email = "ana@example.test", phone = "(312) 555-0101" },
            address,
            instructions,
            pickupAt,
            replaces,
            replacesAttempt,
        };

    private async Task<HttpResponseMessage> PlaceAsync(object order, Guid? key = null, string store = "austin", HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/{store}/orders") { Content = JsonContent.Create(order) };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return await (browser ?? _visitor).SendAsync(request, Ct);
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, string code, HttpStatusCode status = HttpStatusCode.Conflict)
    {
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));
        await ProblemResponse.ShouldBeAsync(response, status, code);
        return body;
    }

    private async Task<List<string>> ErrorFieldsAsync(object order)
    {
        using var response = await PlaceAsync(order);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private async Task<JsonElement> OptionsAsync()
    {
        using var response = await _visitor.GetAsync("/api/storefront/austin/checkout", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<List<DateTimeOffset>> PickupTimesAsync() =>
        [.. (await OptionsAsync()).GetProperty("pickupTimes").EnumerateArray().Select(time => time.GetDateTimeOffset())];

    private async Task NothingHappenedAsync()
    {
        (await OrdersAsync()).ShouldBeEmpty();
        _gateway.Calls.ShouldBeEmpty();
    }

    private Task<List<Order>> OrdersAsync() =>
        InTenantAsync(db => db.Orders.Include(order => order.Payments).Include(order => order.History).AsSplitQuery().OrderBy(order => order.Number).ToListAsync(Ct));

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
