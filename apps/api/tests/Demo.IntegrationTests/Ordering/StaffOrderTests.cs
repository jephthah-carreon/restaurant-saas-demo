using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Checkout;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Ordering;

/// <summary>A store's staff see its orders and move them along (D9.4 (5), (6), D5.2).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StaffOrderTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateTime _noon = new(2025, 12, 23, 18, 0, 0, DateTimeKind.Utc);

    private readonly string _host = $"s-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly ScriptedGateway _gateway = new();
    private readonly MeanwhileInterceptor _meanwhile = new();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _austin;
    private Guid _boston;
    private Guid _owner;
    private HttpClient _staff = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "staff-orders");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        await InTenantAsync(OrderableStore.AddAsync);
        await InTenantAsync(db =>
        {
            var side = db.ModifierGroups.Add(new() { Name = "Side" }).Entity;
            db.ModifierOptions.Add(new() { ModifierGroupId = side.Id, Name = "Onion rings" });
            return db.SaveChangesAsync(Ct);
        });
        await TenantRows.AddStoreAsync(sql, _tenant, "boston");
        var stores = await InTenantAsync(db => db.Stores.ToDictionaryAsync(store => store.Slug, store => store.Id, Ct));
        (_austin, _boston) = (stores["austin"], stores["boston"]);
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .AddSingleton<IPaymentGateway>(_gateway)
            .ConfigureDbContext<DemoDbContext>(options => options.AddInterceptors(_meanwhile))));
        var email = SignInRows.NewEmail("owner");
        _owner = await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        _staff = await SignedInAsync(email);
    }

    public async ValueTask DisposeAsync()
    {
        _staff.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task An_order_goes_step_by_step_and_keeps_who_did_what()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));

        foreach (var (from, to) in new[] { ("paid", "preparing"), ("preparing", "ready"), ("ready", "completed") })
        {
            using var moved = await MoveAsync(id, from, to);

            moved.StatusCode.ShouldBe(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync(Ct));
            var body = await BodyAsync(moved);
            body.GetProperty("status").GetString().ShouldBe(to);
            moved.Headers.ETag!.ToString().ShouldBe(body.GetProperty("etag").GetString());
        }

        var order = await OrderAsync(id);
        order.GetProperty("history").EnumerateArray().Select(step => (Text(step, "to"), Text(step, "actorType"), Text(step, "actorName"))).ShouldBe([
            ("awaitingPayment", "customer", null),
            ("paid", "system", null),
            ("preparing", "staffMember", "Owner"),
            ("ready", "staffMember", "Owner"),
            ("completed", "staffMember", "Owner"),
        ]);
        order.GetProperty("nextStatuses").GetArrayLength().ShouldBe(0);
        (await InTenantAsync(db => db.Set<OrderStatusChange>().Where(step => step.ActorId == _owner).CountAsync(Ct))).ShouldBe(3);
    }

    [Fact]
    public async Task An_illegal_step_a_race_and_a_repeat_get_their_own_answers()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));
        (await MoveAsync(id, "paid", "preparing")).Dispose();

        using var illegal = await MoveAsync(id, "preparing", "completed");
        using var late = await MoveAsync(id, "paid", "ready");
        using var repeat = await MoveAsync(id, "paid", "preparing");

        Text((await ProblemAsync(illegal, "order.step_refused")).GetProperty("order"), "status").ShouldBe("preparing");
        var now = (await ProblemAsync(late, "order.moved")).GetProperty("order");
        (Text(now, "status"), Text(now, "actorName")).ShouldBe(("preparing", "Owner"));
        Text(now, "etag").ShouldBe(Text(await OrderAsync(id), "etag"));
        repeat.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderAsync(id)).GetProperty("history").GetArrayLength().ShouldBe(3);
    }

    [Fact]
    public async Task The_same_step_at_the_same_moment_happens_once()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => MoveAsync(id, "paid", "preparing")));

        answers.ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.OK);
        (await OrderAsync(id)).GetProperty("history").GetArrayLength().ShouldBe(3);
    }

    [Theory]
    [InlineData(OrderStatus.Preparing, "ready", "order.moved")]
    [InlineData(null, "preparing", null)]
    public async Task A_change_between_reading_and_saving_is_looked_at_again(OrderStatus? other, string to, string? code)
    {
        // With no other status, something else about the order changes, which is no reason to refuse.
        var id = await AddAsync(Placed(PaidOrder(_austin, await MenuAsync(), 1), order => order.MoveTo(OrderStatus.Preparing, _noon, ActorType.System, null), when: other is not null));
        _meanwhile.Once(() => ChangeAsync(id, order =>
        {
            if (other is null)
            {
                order.DeliveryCostMinor = 1;
            }
            else
            {
                order.MoveTo(OrderStatus.Ready, _noon, ActorType.System, null);
                order.MoveTo(OrderStatus.Completed, _noon, ActorType.System, null);
            }
        }));

        using var answer = await MoveAsync(id, other is null ? "paid" : "preparing", to);

        _meanwhile.Ran.ShouldBeTrue();
        if (code is null)
        {
            answer.StatusCode.ShouldBe(HttpStatusCode.OK, await answer.Content.ReadAsStringAsync(Ct));
            Text(await OrderAsync(id), "status").ShouldBe(to);
        }
        else
        {
            await ProblemAsync(answer, code);
        }
    }

    [Fact]
    public async Task A_delivery_is_followed_in_its_job()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1, OrderType.Delivery));
        (await MoveAsync(id, "paid", "preparing")).Dispose();
        (await MoveAsync(id, "preparing", "ready")).Dispose();

        using var handedOver = await MoveAsync(id, "ready", "completed");
        using var wayOut = await MoveAsync(id, "ready", "outForDelivery");
        using var delivered = await MoveAsync(id, "outForDelivery", "delivered");

        await ProblemAsync(handedOver, "order.step_refused");
        wayOut.StatusCode.ShouldBe(HttpStatusCode.OK, await wayOut.Content.ReadAsStringAsync(Ct));
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK, await delivered.Content.ReadAsStringAsync(Ct));
        var job = (await InTenantAsync(db => db.Set<DeliveryJob>().ToListAsync(Ct))).ShouldHaveSingleItem();
        (job.OrderId, job.Provider, job.Status).ShouldBe((id, DeliveryProvider.Manual, DeliveryStatus.Delivered));
        job.OutAtUtc.ShouldNotBeNull();
        job.DeliveredAtUtc!.Value.ShouldBeGreaterThanOrEqualTo(job.OutAtUtc.Value);
    }

    [Fact]
    public async Task Cancelling_an_unpaid_order_stops_its_payment_and_gives_back_its_pickup_time()
    {
        using var visitor = SignInRows.Browser(_api, _host);
        var times = await PickupTimesAsync(visitor);
        var id = await AddAsync(Unpaid(1, order => order.PickupAtUtc = times[0].UtcDateTime));
        (await PickupTimesAsync(visitor)).ShouldNotContain(times[0]);

        using var cancelled = await MoveAsync(id, "awaitingPayment", "cancelled");

        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        _gateway.Calls.ShouldBe(["cancel pi_1"]);
        Text((await BodyAsync(cancelled)).GetProperty("payments")[0], "state").ShouldBe("cancelled");
        (await PickupTimesAsync(visitor)).ShouldContain(times[0]);
    }

    [Theory]
    [InlineData(PaymentState.Pending, PaymentState.Succeeded)]
    [InlineData(PaymentState.Processing, PaymentState.Processing)]
    [InlineData(PaymentState.Mismatched, PaymentState.Cancelled)]
    public async Task An_order_that_is_being_paid_stays(PaymentState ours, PaymentState theirs)
    {
        _gateway.Cancelling = theirs;
        var id = await AddAsync(Unpaid(1, order => order.Payments[0].Status = ours));

        using var refused = await MoveAsync(id, "awaitingPayment", "cancelled");

        await ProblemAsync(refused, "order.payment_started");
        var order = await OrderAsync(id);
        (Text(order, "status"), Text(order.GetProperty("payments")[0], "state")).ShouldBe(("awaitingPayment", JsonNamingPolicy.CamelCase.ConvertName(ours.ToString())));
    }

    [Fact]
    public async Task An_order_stays_when_the_payment_provider_does_not_answer()
    {
        _gateway.CancelFails = PaymentFailure.Unknown;
        var id = await AddAsync(Unpaid(1));

        using var refused = await MoveAsync(id, "awaitingPayment", "cancelled");

        await ProblemAsync(refused, "checkout.payment_unavailable", HttpStatusCode.ServiceUnavailable);
        Text(await OrderAsync(id), "status").ShouldBe("awaitingPayment");
    }

    [Theory]
    [InlineData(PaymentProviders.Test, PaymentProviders.Stripe, HttpStatusCode.OK)]
    [InlineData(PaymentProviders.Stripe, PaymentProviders.Test, HttpStatusCode.ServiceUnavailable)]
    public async Task Another_provider_never_says_that_a_payment_stopped(string took, string now, HttpStatusCode expected)
    {
        _gateway.Provider = now;
        var id = await AddAsync(Unpaid(1, order =>
        {
            order.Payments.Clear();
            order.Payments.Add(new() { Provider = took, ProviderPaymentId = "pi_1", AmountMinor = 3000 });
        }));

        using var answer = await MoveAsync(id, "awaitingPayment", "cancelled");

        answer.StatusCode.ShouldBe(expected, await answer.Content.ReadAsStringAsync(Ct));
        Text(await OrderAsync(id), "status").ShouldBe(expected == HttpStatusCode.OK ? "cancelled" : "awaitingPayment");
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Orders_that_wait_for_their_payment_have_their_own_list()
    {
        await AddAsync(Unpaid(1));
        await AddAsync(Unpaid(2));
        await AddAsync(PaidOrder(_austin, await MenuAsync(), 3));

        Numbers(await GetAsync($"{Orders(_austin)}/unpaid")).ShouldBe([2, 1]);
    }

    [Fact]
    public async Task A_paid_order_is_not_cancelled_or_marked_paid_by_hand()
    {
        var menu = await MenuAsync();
        var paid = await AddAsync(PaidOrder(_austin, menu, 1));
        var unpaid = await AddAsync(Unpaid(2));

        using var cancel = await MoveAsync(paid, "paid", "cancelled");
        using var pay = await MoveAsync(unpaid, "awaitingPayment", "paid");

        await ProblemAsync(cancel, "order.step_refused");
        await ProblemAsync(pay, "order.step_refused");
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_kitchen_sees_only_paid_orders_that_are_not_done_the_longest_waiting_first()
    {
        var menu = await MenuAsync();
        var moves = new (int Number, OrderType Type, OrderStatus[] Steps)[]
        {
            (1, OrderType.Pickup, [OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Completed]),
            (2, OrderType.Delivery, [OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Delivered]),
            (3, OrderType.Delivery, [OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery]),
            (4, OrderType.Pickup, [OrderStatus.Preparing, OrderStatus.Ready]),
            (5, OrderType.Pickup, [OrderStatus.Preparing]),
            (6, OrderType.Pickup, []),
        };
        foreach (var (number, type, steps) in moves.Reverse())
        {
            await AddAsync(Placed(PaidOrder(_austin, menu, number, type), order => Array.ForEach(steps, step => order.MoveTo(step, _noon, ActorType.System, null))));
        }

        await ChangeAsync(await AddAsync(PaidOrder(_austin, menu, 10, OrderType.Delivery)), order => order.Lines.Add(
            new() { Kind = OrderLineKind.DeliveryFee, Name = "Delivery fee", Quantity = 1, UnitPriceMinor = 0, TotalMinor = 0, SortOrder = 1 }));
        await AddAsync(Unpaid(7));
        await AddAsync(Unpaid(8, order => order.CancelUnpaid(_noon, ActorType.Customer)));
        var expired = await AddAsync(Unpaid(9));
        await SetStatusAsync(expired, OrderStatus.Expired);
        await AddAsync(PaidOrder(_boston, menu, 1));

        var kitchen = await GetAsync($"{Orders(_austin)}/kitchen");

        kitchen.GetProperty("orders").EnumerateArray().Select(order => (order.GetProperty("number").GetInt32(), Text(order, "status"))).ShouldBe(
            [(3, "outForDelivery"), (4, "ready"), (5, "preparing"), (6, "paid"), (10, "paid")]);
        kitchen.GetProperty("orders").EnumerateArray().ShouldAllBe(order => order.GetProperty("lines").GetArrayLength() == 1, "a fee is nothing to make");
        (kitchen.GetProperty("canChange").GetBoolean(), kitchen.GetProperty("hasMore").GetBoolean()).ShouldBe((true, false));
        var order = kitchen.GetProperty("orders")[3];
        order.GetProperty("lines").EnumerateArray().Select(line => (Text(line, "name"), line.GetProperty("quantity").GetInt32(), line.GetProperty("options")[0].GetString()))
            .ShouldBe([("Burger", 2, "Onion rings")]);
        order.GetProperty("nextStatuses").EnumerateArray().Select(status => status.GetString()).ShouldBe(["preparing"]);
        order.GetProperty("paidAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(_noon.AddMinutes(7)));
    }

    [Fact]
    public async Task An_order_paid_late_comes_after_those_the_kitchen_already_had()
    {
        var menu = await MenuAsync();
        await AddAsync(PaidOrder(_austin, menu, 2));
        await AddAsync(Unpaid(1, order => order.MarkPaid(_noon.AddMinutes(25), ActorType.System)));

        Numbers(await GetAsync($"{Orders(_austin)}/kitchen")).ShouldBe([2, 1]);
    }

    [Fact]
    public async Task A_kitchen_with_too_many_orders_to_show_says_so_and_still_gets_the_newest()
    {
        var menu = await MenuAsync();
        await InTenantAsync(db =>
        {
            db.Orders.AddRange(Enumerable.Range(1, 260).Select(number => PaidOrder(_austin, menu, number)));
            return db.SaveChangesAsync(Ct);
        });

        var kitchen = await GetAsync($"{Orders(_austin)}/kitchen");

        Numbers(kitchen).ShouldBe([.. Enumerable.Range(1, 200), .. Enumerable.Range(211, 50)]);
        kitchen.GetProperty("hasMore").GetBoolean().ShouldBeTrue();
    }

    [Theory]
    [InlineData(250, 250, false)]
    [InlineData(251, 250, true)]
    public async Task A_kitchen_leaves_orders_out_only_past_its_limit(int open, int shown, bool more)
    {
        var menu = await MenuAsync();
        await InTenantAsync(db =>
        {
            db.Orders.AddRange(Enumerable.Range(1, open).Select(number => PaidOrder(_austin, menu, number)));
            return db.SaveChangesAsync(Ct);
        });

        var kitchen = await GetAsync($"{Orders(_austin)}/kitchen");

        (Numbers(kitchen).Count, kitchen.GetProperty("hasMore").GetBoolean()).ShouldBe((shown, more));
    }

    [Fact]
    public async Task A_payment_recorded_while_its_order_is_cancelled_wins()
    {
        var id = await AddAsync(Unpaid(1));
        _meanwhile.Once(() => ChangeAsync(id, order => order.MarkPaid(_noon.AddMinutes(5), ActorType.System)));

        using var refused = await MoveAsync(id, "awaitingPayment", "cancelled");

        await ProblemAsync(refused, "order.moved");
        var order = await OrderAsync(id);
        (Text(order, "status"), Text(order.GetProperty("payments")[0], "state")).ShouldBe(("paid", "pending"));
    }

    [Fact]
    public async Task A_cancel_looks_again_when_something_else_changed()
    {
        var id = await AddAsync(Unpaid(1));
        _meanwhile.Once(() => ChangeAsync(id, order => order.DeliveryCostMinor = 1));

        using var cancelled = await MoveAsync(id, "awaitingPayment", "cancelled");

        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        _gateway.Calls.ShouldBe(["cancel pi_1", "cancel pi_1"]);
    }

    [Fact]
    public async Task A_cancel_that_loses_a_deadlock_is_done_again()
    {
        var id = await AddAsync(Unpaid(1));
        await using var other = await sql.OpenAsync();
        Task? rival = null;
        _meanwhile.OnUpdate(async () =>
        {
            // The cancel takes the order's row next, and then waits for the payment's.
            await ExecuteAsync($"""
                SET DEADLOCK_PRIORITY HIGH;
                DECLARE @tenant uniqueidentifier = '{_tenant}';
                EXEC sys.sp_set_session_context N'TenantId', @tenant;
                BEGIN TRANSACTION;
                UPDATE app.Payment SET UpdatedAtUtc = UpdatedAtUtc WHERE OrderId = '{id}';
                """);
            rival = Task.Run(async () =>
            {
                await using var watcher = await sql.OpenAsync();
                await WaitUntilBlockedAsync(watcher, other.ServerProcessId);
                await ExecuteAsync($"UPDATE app.[Order] SET UpdatedAtUtc = UpdatedAtUtc WHERE Id = '{id}'; ROLLBACK;");
            }, Ct);
        });

        using var cancelled = await MoveAsync(id, "awaitingPayment", "cancelled");

        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        await rival.ShouldNotBeNull();
        _gateway.Calls.ShouldBe(["cancel pi_1", "cancel pi_1"], "it began again");

        async Task ExecuteAsync(string statement)
        {
            await using var command = new SqlCommand(statement, other);
            await command.ExecuteNonQueryAsync(Ct);
        }

        static async Task WaitUntilBlockedAsync(SqlConnection watcher, int blocker)
        {
            await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id = @blocker", watcher);
            command.Parameters.AddWithValue("@blocker", blocker);
            for (var tries = 0; (int)(await command.ExecuteScalarAsync(Ct))! == 0; tries++)
            {
                tries.ShouldBeLessThan(200, "the cancel never waited for the other one");
                await Task.Delay(50, Ct);
            }
        }
    }

    [Fact]
    public async Task An_expired_order_isnt_called_paid_when_its_cancel_is_refused()
    {
        var id = await AddAsync(Unpaid(1));
        await SetStatusAsync(id, OrderStatus.Expired);

        using var refused = await MoveAsync(id, "expired", "cancelled");

        Text(await ProblemAsync(refused, "order.step_refused"), "detail").ShouldBe("An order can't go to that status from the one it has.");
    }

    [Fact]
    public async Task The_list_is_newest_first_in_pages_with_filters()
    {
        var menu = await MenuAsync();
        foreach (var number in Enumerable.Range(1, 5))
        {
            await AddAsync(PaidOrder(_austin, menu, number, number == 2 ? OrderType.Delivery : OrderType.Pickup));
        }

        await AddAsync(Unpaid(6));
        await AddAsync(PaidOrder(_austin, menu, 1, day: 1));
        await AddAsync(PaidOrder(_boston, menu, 1));

        var first = await GetAsync($"{Orders(_austin)}?limit=3");
        var second = await GetAsync($"{Orders(_austin)}?limit=4&cursor={Text(first, "nextCursor")}");

        Numbers(first).ShouldBe([1, 6, 5]);
        Numbers(second).ShouldBe([4, 3, 2, 1]);
        Text(second, "nextCursor").ShouldBeNull();
        Numbers(await GetAsync($"{Orders(_austin)}?status=awaitingPayment,ready")).ShouldBe([6]);
        Numbers(await GetAsync($"{Orders(_austin)}?type=delivery")).ShouldBe([2]);
        Numbers(await GetAsync($"{Orders(_austin)}?from=2025-12-24")).ShouldBe([1]);
        Numbers(await GetAsync($"{Orders(_austin)}?to=2025-12-23&limit=1")).ShouldBe([6]);
        var summary = second.GetProperty("orders")[2];
        (Text(summary, "customerName"), Text(summary, "type"), Text(summary, "businessDate"), summary.GetProperty("total").GetProperty("amount").GetInt64())
            .ShouldBe(("Ana Reyes", "delivery", "2025-12-23", 3000));
    }

    [Fact]
    public async Task Search_finds_an_order_by_its_number_or_its_customer()
    {
        var menu = await MenuAsync();
        await AddAsync(PaidOrder(_austin, menu, 12));
        await AddAsync(Placed(PaidOrder(_austin, menu, 13), order =>
            (order.CustomerName, order.CustomerEmail, order.CustomerPhone) = ("Sam 100% Diaz", "sam.12@example.test", "+1 512.555.0199")));
        await AddAsync(Placed(PaidOrder(_austin, menu, 14), order => (order.CustomerName, order.CustomerEmail, order.CustomerPhone) = (null, null, null)));
        await AddAsync(PaidOrder(_austin, menu, 12, day: 1));
        await AddAsync(PaidOrder(_boston, menu, 12));

        await ShouldFindAsync("12", 12, 12);
        await ShouldFindAsync("#13", 13);
        await ShouldFindAsync(" reyes ", 12, 12);
        await ShouldFindAsync("sam.12@", 13);
        await ShouldFindAsync("100%", 13);
        await ShouldFindAsync("a%z");
        await ShouldFindAsync("312 5550", 12, 12);
        await ShouldFindAsync("5125550199", 13);
        await ShouldFindAsync("(999) 555");
        await ShouldFindAsync(" ", 12, 14, 13, 12);
        Numbers(await GetAsync($"{Orders(_austin)}?search=reyes&to=2025-12-23")).ShouldBe([12]);

        async Task ShouldFindAsync(string search, params int[] numbers) =>
            Numbers(await GetAsync($"{Orders(_austin)}?search={Uri.EscapeDataString(search)}")).ShouldBe(numbers, ignoreOrder: false, search);
    }

    [Theory]
    [InlineData("search=12345678901234567890123456789012345678901234567890123456789012345678901234567890x", "search")]
    [InlineData("status=done", "status")]
    [InlineData("status=1", "status")]
    [InlineData("type=pickup,drone", "type")]
    [InlineData("limit=0", "limit")]
    [InlineData("limit=201", "limit")]
    [InlineData("from=2025-12-24&to=2025-12-23", "to")]
    [InlineData("cursor=nonsense", "cursor")]
    public async Task A_filter_that_means_nothing_is_refused(string query, string field)
    {
        using var response = await _staff.GetAsync($"{Orders(_austin)}?{query}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
    }

    [Fact]
    public async Task One_order_shows_what_was_sold_to_whom_and_how_it_was_paid()
    {
        var id = await AddAsync(Placed(PaidOrder(_austin, await MenuAsync(), 1, OrderType.Delivery), order => order.Taxes.AddRange(
            new() { Code = "state", Name = "State tax", Rate = 0.06m, TaxableMinor = 0, TaxMinor = 0, SortOrder = 0 },
            new() { Code = "city", Name = "City tax", Rate = 0.01m, TaxableMinor = 0, TaxMinor = 0, SortOrder = 1 })));

        using var response = await _staff.GetAsync($"{Orders(_austin)}/{id}", Ct);

        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var order = await BodyAsync(response);
        response.Headers.ETag!.ToString().ShouldBe(Text(order, "etag"));
        (Text(order.GetProperty("customer"), "email"), Text(order.GetProperty("address"), "line1")).ShouldBe(("ana@example.test", "1 Main St"));
        var line = order.GetProperty("lines")[0];
        (Text(line, "kind"), Text(line, "name"), line.GetProperty("total").GetProperty("amount").GetInt64()).ShouldBe(("item", "Burger", 3000));
        (Text(order.GetProperty("payments")[0], "state"), Text(order.GetProperty("payments")[0], "cardLast4")).ShouldBe(("succeeded", "4242"));
        order.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        order.GetProperty("taxes").EnumerateArray().Select(tax => Text(tax, "name")).ShouldBe(["State tax", "City tax"], "the store's order");
        order.ToString().ShouldNotContain("pi_");
    }

    [Fact]
    public async Task Staff_never_hear_of_another_stores_orders()
    {
        var menu = await MenuAsync();
        var ours = await AddAsync(PaidOrder(_austin, menu, 1));
        var theirs = await AddAsync(PaidOrder(_boston, menu, 1));
        using var cook = await MemberAsync(_austin, Permissions.Orders.Read, Permissions.Orders.Manage);

        using var list = await cook.GetAsync(Orders(_boston), Ct);
        using var kitchen = await cook.GetAsync($"{Orders(_boston)}/kitchen", Ct);
        using var direct = await cook.GetAsync($"{Orders(_boston)}/{theirs}", Ct);
        using var through = await cook.GetAsync($"{Orders(_austin)}/{theirs}", Ct);
        using var ownersThrough = await _staff.GetAsync($"{Orders(_austin)}/{theirs}", Ct);
        using var move = await MoveAsync(theirs, "paid", "preparing", cook);
        using var owners = await MoveAsync(theirs, "paid", "preparing");
        using var own = await MoveAsync(ours, "paid", "preparing", cook);

        foreach (var refused in new[] { list, kitchen, direct, through, ownersThrough, move, owners })
        {
            await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.NotFound, "request.not_found");
        }

        own.StatusCode.ShouldBe(HttpStatusCode.OK, await own.Content.ReadAsStringAsync(Ct));
        (await InTenantAsync(db => db.Orders.SingleAsync(order => order.Id == theirs, Ct))).Status.ShouldBe(OrderStatus.Paid);
    }

    [Fact]
    public async Task Someone_who_left_is_still_named()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));
        using var cook = await MemberAsync(_austin, Permissions.Orders.Read, Permissions.Orders.Manage);
        (await MoveAsync(id, "paid", "preparing", cook)).Dispose();
        var member = await InTenantAsync(db => db.Memberships.Where(row => row.Id != _owner).Select(row => row.Id).SingleAsync(Ct));

        await SignInRows.ArchiveMemberAsync(sql, _tenant, member);

        Text((await OrderAsync(id)).GetProperty("history")[2], "actorName").ShouldBe("Member");
    }

    [Fact]
    public async Task Reading_and_moving_need_their_permissions()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));
        using var reader = await MemberAsync(_austin, Permissions.Orders.Read);
        using var stranger = await MemberAsync(_austin, Permissions.Menus.Read);

        using var refused = await MoveAsync(id, "paid", "preparing", reader);
        using var unseen = await stranger.GetAsync(Orders(_austin), Ct);
        var kitchen = await GetAsync($"{Orders(_austin)}/kitchen", reader);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, "permission.denied");
        await ProblemResponse.ShouldBeAsync(unseen, HttpStatusCode.Forbidden, "permission.denied");
        (kitchen.GetProperty("canChange").GetBoolean(), Text(kitchen, "readOnlyReason")).ShouldBe((false, "Your role can't change orders."));
    }

    [Fact]
    public async Task A_support_session_looks_until_changes_are_allowed_and_is_named_as_support()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));
        var email = SignInRows.NewEmail("staff");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        using var admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Ticket 2001" }, Ct);
        var session = (await BodyAsync(started)).GetProperty("id").GetGuid();
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var code = new Uri(Text(await BodyAsync(handoff), "url")!).Fragment["#code=".Length..];
        using var support = SignInRows.Browser(_api, _host);
        (await support.PostAsJsonAsync("/api/auth/support", new { code }, Ct)).Dispose();

        var kitchen = await GetAsync($"{Orders(_austin)}/kitchen", support);
        using var refused = await MoveAsync(id, "paid", "preparing", support);
        (await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct)).Dispose();
        using var moved = await MoveAsync(id, "paid", "preparing", support);

        (kitchen.GetProperty("canChange").GetBoolean(), Text(kitchen, "readOnlyReason")).ShouldBe((false, "This support session can only look."));
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        moved.StatusCode.ShouldBe(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync(Ct));
        Text((await OrderAsync(id)).GetProperty("history")[2], "actorName").ShouldBe("Platform Support");
    }

    [Fact]
    public async Task A_change_says_which_status_it_wants_and_expects()
    {
        var id = await AddAsync(PaidOrder(_austin, await MenuAsync(), 1));

        using var empty = await _staff.PostAsJsonAsync($"{Orders(_austin)}/{id}/status", new { }, Ct);
        using var unknown = await MoveAsync(id, "paid", "eaten");

        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(empty)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["Status", "ExpectedStatus"]);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    /// <summary>What an order points at on the scope's tenant's menu, which needs an item and an option.</summary>
    internal static async Task<Menu> MenuAsync(DemoDbContext db) => new(
        await db.Menus.Select(menu => menu.Id).SingleAsync(Ct),
        await db.MenuItems.Select(item => item.Id).FirstAsync(Ct),
        await db.ModifierOptions.Select(option => option.Id).FirstAsync(Ct));

    /// <summary>A paid order of 30.00 USD for two burgers with onion rings, placed <paramref name="number"/> minutes past noon.</summary>
    internal static Order PaidOrder(Guid storeId, Menu menu, int number, OrderType type = OrderType.Pickup, int day = 0) =>
        Placed(NewOrder(storeId, menu, number, _noon.AddDays(day).AddMinutes(number), type), order =>
        {
            order.Payments.Add(new()
            {
                Provider = PaymentProviders.Test,
                ProviderPaymentId = $"pi_{Guid.NewGuid():N}",
                AmountMinor = 3000,
                Status = PaymentState.Succeeded,
                CardLast4 = "4242",
                PaidAtUtc = order.PlacedAtUtc,
            });
            order.MarkPaid(order.PlacedAtUtc.AddMinutes(1), ActorType.System);
        });

    private static Order Placed(Order order, Action<Order> change, bool when = true)
    {
        if (when)
        {
            change(order);
        }

        return order;
    }

    internal static Order NewOrder(Guid storeId, Menu menu, int number, DateTime placedAt, OrderType type = OrderType.Pickup)
    {
        var order = new Order
        {
            StoreId = storeId,
            MenuId = menu.Id,
            Number = number,
            BusinessDate = DateOnly.FromDateTime(placedAt),
            LocalHour = 12,
            PlacedAtUtc = placedAt,
            Source = OrderSource.Web,
            Type = type,
            Currency = "USD",
            PricesIncludeTax = false,
            SubtotalMinor = 3000,
            ChargesMinor = 0,
            TaxMinor = 0,
            TipMinor = 0,
            TotalMinor = 3000,
            CustomerName = "Ana Reyes",
            CustomerEmail = "ana@example.test",
            CustomerPhone = "(312) 555-0101",
            AddressLine1 = type == OrderType.Delivery ? "1 Main St" : null,
        };
        order.Lines.Add(new()
        {
            Kind = OrderLineKind.Item,
            MenuItemId = menu.ItemId,
            Name = "Burger",
            Quantity = 2,
            UnitPriceMinor = 1500,
            TotalMinor = 3000,
            SortOrder = 0,
            Options = [new() { ModifierOptionId = menu.OptionId, Name = "Onion rings", PriceMinor = 150, SortOrder = 0 }],
        });
        order.History.Add(new() { To = OrderStatus.AwaitingPayment, AtUtc = placedAt, ActorType = ActorType.Customer });
        return order;
    }

    private Func<Menu, Order> Unpaid(int number, Action<Order>? change = null) => menu => Placed(NewOrder(_austin, menu, number, _noon.AddMinutes(number)), order =>
    {
        order.Payments.Add(new() { Provider = PaymentProviders.Test, ProviderPaymentId = $"pi_{number}", AmountMinor = 3000 });
        change?.Invoke(order);
    });

    private async Task<Guid> AddAsync(Func<Menu, Order> order) => await AddAsync(order(await MenuAsync()));

    private Task<Guid> AddAsync(Order order) => InTenantAsync(async db =>
    {
        db.Orders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    });

    private Task<Menu> MenuAsync() => InTenantAsync(MenuAsync);

    private Task<int> ChangeAsync(Guid id, Action<Order> change) => InTenantAsync(async db =>
    {
        change(await db.Orders.AsTracking().SingleAsync(order => order.Id == id, Ct));
        return await db.SaveChangesAsync(Ct);
    });

    private Task<int> SetStatusAsync(Guid id, OrderStatus status) =>
        InTenantAsync(async db =>
        {
            var order = await db.Orders.AsTracking().SingleAsync(row => row.Id == id, Ct);
            db.Entry(order).Property(row => row.Status).CurrentValue = status;
            return await db.SaveChangesAsync(Ct);
        });

    private static string Orders(Guid storeId) => $"/api/backoffice/stores/{storeId}/orders";

    private Task<HttpResponseMessage> MoveAsync(Guid id, string from, string to, HttpClient? browser = null) =>
        (browser ?? _staff).PostAsJsonAsync($"{Orders(_austin)}/{id}/status", new { status = to, expectedStatus = from }, Ct);

    private Task<JsonElement> OrderAsync(Guid id) => GetAsync($"{Orders(_austin)}/{id}");

    private async Task<JsonElement> GetAsync(string path, HttpClient? browser = null)
    {
        using var response = await (browser ?? _staff).GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private static async Task<List<DateTimeOffset>> PickupTimesAsync(HttpClient visitor) =>
        [.. (await visitor.GetFromJsonAsync<JsonElement>("/api/storefront/austin/checkout", Ct)).GetProperty("pickupTimes").EnumerateArray().Select(time => time.GetDateTimeOffset())];

    private static List<int> Numbers(JsonElement page) => [.. page.GetProperty("orders").EnumerateArray().Select(order => order.GetProperty("number").GetInt32())];

    private static string? Text(JsonElement body, string name) => body.GetProperty(name).GetString();

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, string code, HttpStatusCode status = HttpStatusCode.Conflict)
    {
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));
        await ProblemResponse.ShouldBeAsync(response, status, code);
        return body;
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private async Task<HttpClient> MemberAsync(Guid storeId, params string[] permissions)
    {
        var email = SignInRows.NewEmail("cook");
        var member = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, permissions);
        await InTenantAsync(async db =>
        {
            (await db.Memberships.AsTracking().SingleAsync(row => row.Id == member, Ct)).AllStores = false;
            db.MembershipStores.Add(new() { MembershipId = member, StoreId = storeId });
            return await db.SaveChangesAsync(Ct);
        });
        return await SignedInAsync(email);
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    internal sealed record Menu(Guid Id, Guid ItemId, Guid OptionId);

    /// <summary>Does something once, right after the API has read an order to change it.</summary>
    private sealed class MeanwhileInterceptor : DbCommandInterceptor
    {
        private Func<Task>? _work;
        private Func<Task>? _update;

        public bool Ran { get; private set; }

        public void Once(Func<Task> work) => _work = work;

        /// <summary>Does something once, right before the order is saved.</summary>
        public void OnUpdate(Func<Task> work) => _update = work;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            // Its delivery jobs are read right after the order itself.
            if (_work is { } work && command.CommandText.Contains("[DeliveryJob]", StringComparison.Ordinal))
            {
                _work = null;
                await work();
                Ran = true;
            }

            if (_update is { } update && command.CommandText.Contains("UPDATE [app].[Order]", StringComparison.Ordinal))
            {
                _update = null;
                await update();
            }

            return result;
        }
    }
}
