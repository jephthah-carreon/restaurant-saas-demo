using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Payments;
using Demo.Features.Payments;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Checkout;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Email;
using Demo.Platform.Errors;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Ordering;

/// <summary>Staff give money back for a paid order, and the provider says what became of it (D10.4).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RefundTests(SqlServerFixture sql) : IAsyncLifetime
{
    /// <summary>Two burgers of 15.50 with 8.25% tax, 2.56, and a tip of 3.00.</summary>
    private const long Total = 3656;

    private readonly string _host = $"r-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly ScriptedGateway _gateway = new();
    private readonly Meanwhile _meanwhile = new();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _store;
    private Guid _burger;
    private Guid _owner;
    private Guid _order;
    private Guid _line;
    private string _token = null!;
    private HttpClient _staff = null!;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "refunds");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        _store = await InTenantAsync(db => db.Stores.Select(store => store.Id).SingleAsync(Ct));
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .AddSingleton<IPaymentGateway>(_gateway)
            .ConfigureDbContext<DemoDbContext>(options => options.AddInterceptors(_meanwhile))));
        var email = SignInRows.NewEmail("owner");
        _owner = await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        _staff = await SignedInAsync(email);
        _visitor = SignInRows.Browser(_api, _host);
        using var placed = await PlaceAsync();
        placed.StatusCode.ShouldBe(HttpStatusCode.Created, await placed.Content.ReadAsStringAsync(Ct));
        _token = Text(await BodyAsync(placed), "token")!;
        // The store takes no tips at checkout here, so the tip is added to what is to be paid.
        await InTenantAsync(db => db.Orders.ExecuteUpdateAsync(set => set.SetProperty(order => order.TipMinor, 300).SetProperty(order => order.TotalMinor, Total), Ct));
        await InTenantAsync(db => db.Set<Payment>().ExecuteUpdateAsync(set => set.SetProperty(payment => payment.AmountMinor, Total), Ct));
        var saved = await SavedAsync();
        (_order, _line) = (saved.Id, saved.Lines[0].Id);
        await HappenedAsync(new PaymentSucceeded("evt_paid", saved.Payments[0].ProviderPaymentId!, _tenant, _order, Total, "USD", DateTime.UtcNow));
        await HappenedAsync(new PaymentMethodUsed("evt_card", saved.Payments[0].ProviderPaymentId!, _tenant, _order, "card", "visa", "4242"));
        _gateway.Calls.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        _staff.Dispose();
        _visitor.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task Everything_goes_back_with_the_tip_and_the_order_goes_on()
    {
        using var made = await RefundAsync(new { kind = "full", reason = "quality", note = "  Cold when it came " });

        made.StatusCode.ShouldBe(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));
        var body = await BodyAsync(made);
        made.Headers.ETag!.ToString().ShouldBe(Text(body, "etag"));
        (Text(body, "status"), Text(body, "paymentStatus"), Minor(body, "refunded"), body.GetProperty("canRefund").GetBoolean())
            .ShouldBe(("paid", "refunded", Total, false));
        var refund = body.GetProperty("refunds").EnumerateArray().ShouldHaveSingleItem();
        (Text(refund, "status"), Text(refund, "reason"), Text(refund, "note")).ShouldBe(("succeeded", "quality", "Cold when it came"));
        (Minor(refund, "amount"), Minor(refund, "tax"), Minor(refund, "tip")).ShouldBe((Total, 256, 300));
        var line = refund.GetProperty("lines").EnumerateArray().ShouldHaveSingleItem();
        (line.GetProperty("lineId").GetGuid(), line.GetProperty("quantity").GetInt32(), Minor(line, "amount")).ShouldBe((_line, 2, 3356));
        var saved = (await SavedAsync()).Refunds.ShouldHaveSingleItem();
        _gateway.Calls.ShouldBe([$"refund {saved.Id:N} {Total} USD"]);
        saved.ProviderRefundId.ShouldBe($"re_{saved.Id:N}");
        var store = await InTenantAsync(db => db.Stores.SingleAsync(Ct));
        new TradingDay(saved.BusinessDate, saved.LocalHour).ShouldBe(store.TradingDayAt(saved.CreatedAtUtc));
    }

    [Fact]
    public async Task No_note_is_kept_on_an_order_whose_customer_was_erased()
    {
        await InTenantAsync(db => db.Orders.ExecuteUpdateAsync(set => set.SetProperty(order => order.DetailsErasedAtUtc, DateTime.UtcNow), Ct));

        using var made = await RefundAsync(new { kind = "full", reason = "quality", note = "Dana Rivers called" });

        made.StatusCode.ShouldBe(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));
        (await SavedAsync()).Refunds.ShouldHaveSingleItem().Note.ShouldBeNull();
    }

    [Fact]
    public async Task A_refund_sent_again_after_its_customer_was_erased_shows_nothing_of_them()
    {
        var (body, etag, key) = (new { kind = "full", reason = "late", note = "Ana called", cancelOrder = true }, await ETagAsync(), Guid.NewGuid().ToString());
        using var made = await RefundAsync(body, etag, key: key);
        made.StatusCode.ShouldBe(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));
        var customer = await InTenantAsync(db => db.Customers.SingleAsync(Ct));
        (await made.Content.ReadAsStringAsync(Ct)).ShouldContain(customer.Email!);
        using var erased = await _staff.PostAsync($"/api/backoffice/customers/{customer.Id}/erase", null, Ct);
        erased.StatusCode.ShouldBe(HttpStatusCode.NoContent, await erased.Content.ReadAsStringAsync(Ct));

        using var again = await RefundAsync(body, etag, key: key);

        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, ErrorCatalogue.Conflict.Code);
        (await SavedAsync()).Refunds.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Parts_add_up_to_exactly_what_was_paid_for_each_tax()
    {
        using var line = await RefundAsync(new { kind = "lines", lines = new[] { new { lineId = _line, quantity = 1 } }, reason = "wrongItem" });
        using var amount = await RefundAsync(new { kind = "amount", amount = Usd(501), reason = "late" });
        using var tip = await RefundAsync(new { kind = "amount", tip = Usd(100), reason = "late" });
        using var rest = await RefundAsync(new { kind = "full", reason = "other" });

        Minor(await BodyAsync(line), "refunded").ShouldBe(1678);
        Text(await BodyAsync(amount), "paymentStatus").ShouldBe("partiallyRefunded");
        tip.StatusCode.ShouldBe(HttpStatusCode.OK, await tip.Content.ReadAsStringAsync(Ct));
        Text(await BodyAsync(rest), "paymentStatus").ShouldBe("refunded");
        var order = await SavedAsync();
        order.Refunds.Select(refund => (refund.AmountMinor, refund.TaxMinor, refund.TipMinor)).ShouldBe([(1678, 128, 0), (501, 38, 0), (100, 0, 100), (1377, 90, 200)]);
        order.Refunds.SelectMany(refund => refund.Lines).SelectMany(share => share.Taxes).Sum(share => share.TaxMinor).ShouldBe(order.TaxMinor);
        (order.RefundedMinor, order.Refunds.Sum(refund => refund.AmountMinor)).ShouldBe((Total, Total));
    }

    [Theory]
    [InlineData("""{"kind":"lines","reason":"late","lines":[{"lineId":"LINE","quantity":1}],"tip":{"amount":100,"currency":"USD"}}""")]
    [InlineData("""{"kind":"amount","reason":"late","amount":{"amount":501,"currency":"USD"}}""")]
    [InlineData("""{"kind":"full","reason":"late","cancelOrder":true}""")]
    public async Task A_preview_shows_exactly_what_the_refund_then_gives_back(string sent)
    {
        var body = JsonDocument.Parse(sent.Replace("LINE", _line.ToString(), StringComparison.Ordinal)).RootElement;

        using var shown = await PreviewAsync(body);
        shown.StatusCode.ShouldBe(HttpStatusCode.OK, await shown.Content.ReadAsStringAsync(Ct));
        (await SavedAsync()).Refunds.ShouldBeEmpty();
        _gateway.Calls.ShouldBeEmpty();
        using var made = await RefundAsync(body);

        var (preview, refund) = (await BodyAsync(shown), (await BodyAsync(made)).GetProperty("refunds")[0]);
        foreach (var name in new[] { "amount", "tax", "tip", "lines" })
        {
            preview.GetProperty(name).GetRawText().ShouldBe(refund.GetProperty(name).GetRawText(), name);
        }
    }

    [Fact]
    public async Task A_preview_refuses_what_the_refund_would()
    {
        var etag = await ETagAsync();
        using var reader = await MemberAsync(_store, Permissions.Orders.Read, Permissions.Orders.Manage);
        using var forbidden = await PreviewAsync(new { kind = "full", reason = "late" }, browser: reader);
        using var tooMuch = await PreviewAsync(new { kind = "amount", reason = "late", amount = Usd(3357) });
        using var blind = await PreviewAsync(new { kind = "full", reason = "late" }, etag: "");
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        using var old = await PreviewAsync(new { kind = "full", reason = "late" }, etag);
        using var nothing = await PreviewAsync(new { kind = "full", reason = "late" });

        await ProblemResponse.ShouldBeAsync(forbidden, HttpStatusCode.Forbidden, "permission.denied");
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        blind.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        old.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        await ProblemResponse.ShouldBeAsync(nothing, HttpStatusCode.Conflict, "order.not_refundable");
    }

    [Fact]
    public async Task An_order_says_whether_a_refund_can_cancel_it()
    {
        using var reader = await MemberAsync(_store, Permissions.Orders.Read, Permissions.Orders.Manage);
        var paid = (await OrderAsync(_staff), await OrderAsync(reader));
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        var givenBack = await OrderAsync(_staff);
        using var preview = await PreviewAsync(new { kind = "full", reason = "late", cancelOrder = true });
        var shown = await BodyAsync(preview);
        await ChangeAsync(order => order.MoveTo(OrderStatus.Preparing, DateTime.UtcNow, ActorType.System, null));
        var started = await OrderAsync(_staff);

        (Can(paid.Item1), Can(paid.Item2), Can(givenBack), Can(started)).ShouldBe((true, false, true, false));
        (Minor(shown, "amount"), shown.GetProperty("lines").GetArrayLength()).ShouldBe((0, 0));

        static bool Can(JsonElement order) => order.GetProperty("canCancel").GetBoolean();
    }

    [Fact]
    public async Task Cancelling_after_all_of_the_money_went_back_keeps_the_reason()
    {
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();

        using var cancelled = await RefundAsync(new { kind = "full", reason = "soldOut", note = "Ana called", cancelOrder = true });

        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        var entry = await InTenantAsync(db => db.AuditLog.SingleAsync(row => row.Action == "order.cancelled", Ct));
        (entry.EntityKey, entry.Reason, entry.ActorId).ShouldBe((_order.ToString("D"), "SoldOut", _owner));
        entry.Changes!.ShouldNotContain("Ana called");
    }

    [Fact]
    public async Task The_kitchen_sees_how_many_of_a_dish_were_given_back()
    {
        _gateway.RefundFails = PaymentFailure.Refused;
        (await RefundAsync(Lines(2))).Dispose();
        (await GivenBackAsync()).ShouldBe((2, 0), "a refund that failed gave nothing back");
        _gateway.RefundFails = null;

        using var made = await RefundAsync(Lines(1));

        made.StatusCode.ShouldBe(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));
        (await GivenBackAsync()).ShouldBe((2, 1));

        object Lines(int quantity) => new { kind = "lines", lines = new[] { new { lineId = _line, quantity } }, reason = "soldOut" };

        async Task<(int, int)> GivenBackAsync()
        {
            using var kitchen = await _staff.GetAsync($"/api/backoffice/stores/{_store}/orders/kitchen", Ct);
            var line = (await BodyAsync(kitchen)).GetProperty("orders")[0].GetProperty("lines")[0];
            return (line.GetProperty("quantity").GetInt32(), line.GetProperty("givenBack").GetInt32());
        }
    }

    [Fact]
    public async Task A_combo_without_pickles_goes_back_by_part_and_whole_with_the_exact_tax()
    {
        // Two meals for 30.00 and 2.48 tax: burgers 25.14 and 2.08, colas 4.86 and 0.40.
        var meal = await InTenantAsync(OrderableStore.AddMealAsync);
        using var placed = await PlaceAsync([meal.Line(2)], 3248);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created, await placed.Content.ReadAsStringAsync(Ct));
        var order = await InTenantAsync(db => db.Orders.Include(row => row.Payments).Include(row => row.Lines.OrderBy(line => line.SortOrder)).SingleAsync(row => row.Number == 2, Ct));
        await HappenedAsync(new PaymentSucceeded("evt_meal", order.Payments[0].ProviderPaymentId!, _tenant, order.Id, 3248, "USD", DateTime.UtcNow));
        var (combo, burger, cola) = (order.Lines[0].Id, order.Lines[1].Id, order.Lines[2].Id);

        (await InTenantAsync(db => db.OutgoingEmails.Select(email => email.TextBody).ToListAsync(Ct)))
            .ShouldContain(text => text.Contains("2 x Burger meal: 30.00\n   2 x Burger (No pickles)\n   2 x Cola\n", StringComparison.Ordinal));
        using var shown = await RefundAsync(Lines((combo, 1)), key: "", order: order.Id, path: "/refunds/preview");
        Backs(await BodyAsync(shown)).ShouldBe([(combo, 1, 1624), (burger, 1, 1361), (cola, 1, 263)]);
        using var amount = await RefundAsync(new { kind = "amount", amount = Usd(1624), reason = "late" }, key: "", order: order.Id, path: "/refunds/preview");
        Backs(await BodyAsync(amount)).ShouldBe([(burger, 0, 1361), (cola, 0, 263)]);

        using var part = await RefundAsync(Lines((burger, 1)), order: order.Id);
        using var whole = await RefundAsync(Lines((combo, 1)), order: order.Id);
        using var tooMany = await RefundAsync(Lines((combo, 1), (burger, 1)), order: order.Id);
        using var twice = await RefundAsync(Lines((combo, 2)), order: order.Id);
        using var less = await RefundAsync(Lines((combo, 1), (burger, -1)), order: order.Id);
        using var none = await RefundAsync(Lines((combo, 1), (cola, 0)), order: order.Id);
        using var absurd = await RefundAsync(Lines((combo, 1), (cola, int.MaxValue)), order: order.Id);
        foreach (var response in new[] { tooMany, twice, less, none, absurd })
        {
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.BadRequest, "request.invalid");
        }

        using (var kitchen = await _staff.GetAsync($"/api/backoffice/stores/{_store}/orders/kitchen", Ct))
        {
            var lines = (await BodyAsync(kitchen)).GetProperty("orders").EnumerateArray().Single(row => row.GetProperty("number").GetInt32() == 2).GetProperty("lines");
            lines.EnumerateArray().Select(line => (Text(line, "kind"), line.GetProperty("givenBack").GetInt32())).ShouldBe([("combo", 1), ("comboPart", 2), ("comboPart", 1)]);
        }

        using var rest = await RefundAsync(Lines((combo, 1)), order: order.Id);
        var given = await BodyAsync(rest);
        var refunds = given.GetProperty("refunds");
        refunds.EnumerateArray().Select(refund => (Minor(refund, "amount"), Minor(refund, "tax"))).ShouldBe([(1361, 104), (1624, 124), (263, 20)]);
        Backs(refunds[2]).ShouldBe([(combo, 1, 263), (cola, 1, 263)]);
        Text(given, "paymentStatus").ShouldBe("refunded");
        var receipts = (await MailAsync()).Select(mail => mail.TextBody).ToList();
        receipts.ShouldContain(text => text.Contains("\n1 x Burger: -12.57\n", StringComparison.Ordinal));
        receipts.ShouldContain(text => text.Contains("\n1 x Burger meal: -15.00\n   1 x Burger\n   1 x Cola\n", StringComparison.Ordinal));
        receipts.ShouldContain(text => text.Contains("\n1 x Burger meal: -2.43\n   1 x Cola\n", StringComparison.Ordinal));

        static object Lines(params (Guid Id, int Quantity)[] lines) =>
            new { kind = "lines", lines = lines.Select(line => new { lineId = line.Id, quantity = line.Quantity }), reason = "wrongItem" };

        static IEnumerable<(Guid, int, long)> Backs(JsonElement body) => body.GetProperty("lines").EnumerateArray()
            .Select(line => (line.GetProperty("lineId").GetGuid(), line.GetProperty("quantity").GetInt32(), Minor(line, "amount")));
    }

    [Fact]
    public async Task Cancelling_an_order_nobody_started_gives_everything_back()
    {
        using var made = await RefundAsync(new { kind = "full", reason = "soldOut", cancelOrder = true });

        made.StatusCode.ShouldBe(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));
        var order = await SavedAsync();
        (order.Status, order.PaymentStatus, order.CheckoutKey).ShouldBe((OrderStatus.Cancelled, PaymentStatus.Refunded, null));
        var step = await InTenantAsync(db => db.Orders.SelectMany(row => row.History).SingleAsync(row => row.To == OrderStatus.Cancelled, Ct));
        (step.From, step.ActorType, step.ActorId).ShouldBe((OrderStatus.Paid, ActorType.StaffMember, _owner));
        using var tracked = await _visitor.PostAsJsonAsync("/api/storefront/orders/tracking", new { token = _token }, Ct);
        var seen = await BodyAsync(tracked);
        (Text(seen, "status"), Minor(seen, "refunded")).ShouldBe(("cancelled", Total));
    }

    [Fact]
    public async Task An_order_the_kitchen_started_is_refunded_and_not_cancelled()
    {
        await ChangeAsync(order => order.MoveTo(OrderStatus.Preparing, DateTime.UtcNow, ActorType.System, null));

        using var refused = await RefundAsync(new { kind = "full", reason = "late", cancelOrder = true });
        var unchanged = await SavedAsync();
        using var given = await RefundAsync(new { kind = "full", reason = "late" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "order.step_refused");
        unchanged.Refunds.ShouldBeEmpty();
        given.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SavedAsync()).Status.ShouldBe(OrderStatus.Preparing);
    }

    [Fact]
    public async Task A_refund_the_provider_refuses_lets_its_amount_go()
    {
        _gateway.RefundFails = PaymentFailure.Refused;
        using var failed = await RefundAsync(new { kind = "full", reason = "soldOut", cancelOrder = true });
        _gateway.RefundFails = null;
        using var again = await RefundAsync(new { kind = "full", reason = "soldOut" });

        var body = await BodyAsync(failed);
        failed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (Text(body, "status"), Text(body, "paymentStatus"), Minor(body, "refunded"), body.GetProperty("canRefund").GetBoolean())
            .ShouldBe(("cancelled", "paid", 0, true));
        Text(body.GetProperty("refunds")[0], "status").ShouldBe("failed");
        again.StatusCode.ShouldBe(HttpStatusCode.OK, await again.Content.ReadAsStringAsync(Ct));
        var order = await SavedAsync();
        (order.Status, order.PaymentStatus, order.RefundedMinor).ShouldBe((OrderStatus.Cancelled, PaymentStatus.Refunded, Total));
        (await MailAsync()).Count.ShouldBe(1, "the customer hears of the one that worked");
    }

    [Fact]
    public async Task Without_an_answer_the_amount_stays_held_and_the_job_sends_the_same_refund_again()
    {
        _gateway.RefundFails = PaymentFailure.Unknown;
        using var pending = await RefundAsync(new { kind = "amount", amount = Usd(3000), reason = "late" });
        _gateway.RefundFails = null;
        using var tooMuch = await RefundAsync(new { kind = "amount", amount = Usd(500), reason = "late" });

        await RunJobAsync(after: TimeSpan.Zero);
        _gateway.Calls.ShouldBeEmpty("the request that made it goes first");
        (await SavedAsync()).Refunds.ShouldHaveSingleItem().Status.ShouldBe(RefundStatus.Pending);
        await RunJobAsync(after: TimeSpan.FromMinutes(2));
        await RunJobAsync(after: TimeSpan.FromMinutes(3));

        var body = await BodyAsync(pending);
        (Text(body.GetProperty("refunds")[0], "status"), Minor(body, "refunded"), Text(body, "paymentStatus")).ShouldBe(("pending", 3000, "paid"));
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(tooMuch)).GetProperty("errors").GetProperty("Amount")[0].GetString().ShouldBe("Up to 3.56 USD can still go back.");
        var order = await SavedAsync();
        _gateway.Calls.ShouldBe([$"refund {order.Refunds[0].Id:N} 3000 USD"]);
        (order.Refunds[0].Status, order.PaymentStatus).ShouldBe((RefundStatus.Succeeded, PaymentStatus.PartiallyRefunded));
        (await MailAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Our_own_wrong_settings_never_let_go_of_money_that_may_be_gone()
    {
        _gateway.RefundFails = PaymentFailure.Unknown;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        _gateway.RefundFails = PaymentFailure.NotSetUp;
        await RunJobAsync(after: TimeSpan.FromMinutes(2));
        var held = await SavedAsync();
        await RefundedAsync(held, RefundStatus.Succeeded, "evt_1");

        (held.Refunds[0].Status, held.RefundedMinor, held.Refunds[0].SentAtUtc is null).ShouldBe((RefundStatus.Pending, Total, false));
        (await SavedAsync()).PaymentStatus.ShouldBe(PaymentStatus.Refunded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Erasing_the_customer_while_the_money_goes_back_is_no_error(bool afterAsking)
    {
        Task EraseNoteAsync() => InTenantAsync(db => db.Set<Refund>().ExecuteUpdateAsync(set => set.SetProperty(refund => refund.Note, (string?)null), Ct));
        if (afterAsking)
        {
            _gateway.WhileRefunding = EraseNoteAsync;
            _gateway.RefundFails = PaymentFailure.NotSetUp;
        }
        else
        {
            _meanwhile.Before("UPDATE [app].[Refund] SET [SentAtUtc]", time: 1, EraseNoteAsync);
        }

        using var made = await RefundAsync(new { kind = "full", reason = "late", note = "Dana Rivers called" });

        made.StatusCode.ShouldBe(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));
        _meanwhile.Ran.ShouldBe(!afterAsking);
        var refund = (await SavedAsync()).Refunds.ShouldHaveSingleItem();
        (refund.Note, refund.Status, refund.SentAtUtc is null)
            .ShouldBe((null, afterAsking ? RefundStatus.Pending : RefundStatus.Succeeded, afterAsking));
    }

    [Fact]
    public async Task A_refund_that_never_reached_the_provider_is_sent_however_old_it_is()
    {
        _gateway.RefundFails = PaymentFailure.NotSetUp;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        _gateway.RefundFails = null;

        await RunJobAsync(after: TimeSpan.FromDays(3));

        (await SavedAsync()).PaymentStatus.ShouldBe(PaymentStatus.Refunded);
    }

    [Fact]
    public async Task A_refusal_does_not_undo_what_the_providers_message_said()
    {
        _gateway.WhileRefunding = async () => await RefundedAsync(await SavedAsync(), RefundStatus.Succeeded, "evt_fast");
        _gateway.RefundFails = PaymentFailure.AlreadyRefunded;

        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();

        var order = await SavedAsync();
        (order.PaymentStatus, order.RefundedMinor).ShouldBe((PaymentStatus.Refunded, Total));
    }

    [Fact]
    public async Task An_order_whose_money_went_back_before_can_still_be_cancelled()
    {
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();

        using var cancelled = await RefundAsync(new { kind = "full", reason = "late", cancelOrder = true });

        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        var order = await SavedAsync();
        (order.Status, order.Refunds.Count, _gateway.Calls.Count).ShouldBe((OrderStatus.Cancelled, 1, 1));
    }

    [Fact]
    public async Task A_receipt_with_prices_that_include_tax_shows_the_tax_in_them()
    {
        await InTenantAsync(db => db.Orders.ExecuteUpdateAsync(set => set
            .SetProperty(order => order.PricesIncludeTax, true)
            .SetProperty(order => order.SubtotalMinor, 3100)
            .SetProperty(order => order.TotalMinor, 3400), Ct));

        (await RefundAsync(new { kind = "lines", lines = new[] { new { lineId = _line, quantity = 1 } }, reason = "quality" })).Dispose();

        var mail = (await MailAsync()).ShouldHaveSingleItem();
        mail.TextBody.ShouldContain("1 x Burger: -15.50");
        mail.TextBody.ShouldMatch("Includes .+: -1.28");
        mail.TextBody.ShouldContain("Total given back: -15.50 USD");
    }

    [Fact]
    public async Task A_refund_older_than_the_provider_remembers_is_not_sent_again()
    {
        _gateway.RefundFails = PaymentFailure.Unknown;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        _gateway.RefundFails = null;

        await Should.ThrowAsync<JobFoundProblemException>(() => RunJobAsync(after: TimeSpan.FromHours(23.5)));

        _gateway.Calls.ShouldBeEmpty();
        var order = await SavedAsync();
        (order.Refunds[0].Status, order.RefundedMinor).ShouldBe((RefundStatus.Pending, Total));
    }

    [Theory]
    [InlineData(0.1, RefundStatus.Succeeded, Total)]
    [InlineData(30, RefundStatus.Succeeded, Total)]
    [InlineData(30, RefundStatus.Failed, 0)]
    public async Task A_refund_the_provider_turns_out_to_have_is_settled_and_not_sent_again(double hours, RefundStatus status, long refunded)
    {
        _gateway.RefundFails = PaymentFailure.Unknown;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        _gateway.RefundFails = null;
        _gateway.Made = new("re_found", status);

        await RunJobAsync(after: TimeSpan.FromHours(hours));

        _gateway.Calls.ShouldBeEmpty();
        var order = await SavedAsync();
        (order.Refunds[0].Status, order.Refunds[0].ProviderRefundId, order.RefundedMinor).ShouldBe((status, "re_found", refunded));
    }

    [Fact]
    public async Task A_refund_that_cannot_be_looked_up_keeps_its_money_and_waits()
    {
        _gateway.RefundFails = PaymentFailure.Unknown;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        (_gateway.RefundFails, _gateway.FindRefundFails) = (null, PaymentFailure.Refused);

        await RunJobAsync(after: TimeSpan.FromMinutes(2));

        _gateway.Calls.ShouldBeEmpty();
        var order = await SavedAsync();
        (order.Refunds[0].Status, order.RefundedMinor).ShouldBe((RefundStatus.Pending, Total));
    }

    [Fact]
    public async Task A_failed_refund_is_brought_up_until_another_takes_its_place()
    {
        _gateway.RefundFails = PaymentFailure.Refused;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        _gateway.RefundFails = null;
        var before = await FailedAsync();

        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();

        before.ShouldBe((true, 1, 1));
        (await FailedAsync()).ShouldBe((false, 0, 0));
    }

    [Fact]
    public async Task A_refund_for_something_else_does_not_take_the_place_of_one_that_failed()
    {
        var burger = new { kind = "lines", lines = new[] { new { lineId = _line, quantity = 1 } }, reason = "wrongItem" };
        (await RefundAsync(burger)).Dispose();
        var first = await SavedAsync();
        (await RefundAsync(burger)).Dispose();
        await RefundedAsync(first, RefundStatus.Failed, "evt_1");
        var known = await FailedAsync();

        (await RefundAsync(new { kind = "amount", tip = Usd(100), reason = "late" })).Dispose();
        var tipped = await FailedAsync();
        (await RefundAsync(burger)).Dispose();

        (known, tipped).ShouldBe(((true, 1, 1), (true, 1, 1)));
        (await FailedAsync()).ShouldBe((false, 0, 0));
    }

    [Fact]
    public async Task Erasing_the_customer_does_not_bring_a_replaced_refund_back()
    {
        _gateway.RefundFails = PaymentFailure.Refused;
        (await RefundAsync(new { kind = "full", reason = "late", note = "Cold" })).Dispose();
        _gateway.RefundFails = null;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();

        // What erasing does to a refund with a note.
        await InTenantAsync(db => db.Orders.SelectMany(order => order.Refunds).Where(refund => refund.Note != null)
            .ExecuteUpdateAsync(set => set.SetProperty(refund => refund.Note, (string?)null).SetProperty(refund => refund.UpdatedAtUtc, DateTime.UtcNow.AddMinutes(1)), Ct));

        (await FailedAsync()).ShouldBe((false, 0, 0));
    }

    [Fact]
    public async Task A_late_payment_that_could_not_go_back_is_brought_up()
    {
        await PaidLateAsync();
        _gateway.RefundFails = PaymentFailure.Refused;

        await RunJobAsync(after: TimeSpan.FromMinutes(2));

        (await FailedAsync()).ShouldBe((true, 1, 1));
    }

    /// <summary>Whether any order in the list says a refund failed, how many a search for those finds, and what the board counts.</summary>
    private async Task<(bool Listed, int Found, int OnBoard)> FailedAsync()
    {
        var path = $"/api/backoffice/stores/{_store}/orders";
        var all = await _staff.GetFromJsonAsync<JsonElement>(path, Ct);
        var found = await _staff.GetFromJsonAsync<JsonElement>($"{path}?refundFailed=true", Ct);
        var board = await _staff.GetFromJsonAsync<JsonElement>($"{path}/kitchen", Ct);
        return (
            all.GetProperty("orders").EnumerateArray().Any(order => order.GetProperty("refundFailed").GetBoolean()),
            found.GetProperty("orders").GetArrayLength(),
            board.GetProperty("failedRefunds").GetInt32());
    }

    [Fact]
    public async Task A_slow_refund_is_settled_by_the_providers_message_and_can_still_fail_later()
    {
        _gateway.Refunding = RefundStatus.Pending;
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        var before = await SavedAsync();
        await RunJobAsync(after: TimeSpan.FromMinutes(2));

        await RefundedAsync(before, RefundStatus.Succeeded, "evt_1");
        await RefundedAsync(before, RefundStatus.Succeeded, "evt_2");
        var through = await SavedAsync();
        await RefundedAsync(before, RefundStatus.Failed, "evt_3");
        await RefundedAsync(before, RefundStatus.Succeeded, "evt_4");
        var failed = await SavedAsync();

        (before.PaymentStatus, before.RefundedMinor, before.Refunds[0].ProviderRefundId is null).ShouldBe((PaymentStatus.Paid, Total, false));
        _gateway.Calls.Count.ShouldBe(1, "the provider has it already");
        (through.PaymentStatus, through.RefundedMinor).ShouldBe((PaymentStatus.Refunded, Total));
        through.RowVersion.ShouldNotBe(before.RowVersion);
        (failed.Refunds[0].Status, failed.PaymentStatus, failed.RefundedMinor).ShouldBe((RefundStatus.Failed, PaymentStatus.Paid, 0));
        (await MailAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_providers_message_can_come_before_its_answer()
    {
        _gateway.WhileRefunding = async () => await RefundedAsync(await SavedAsync(), RefundStatus.Succeeded, "evt_fast");

        using var made = await RefundAsync(new { kind = "full", reason = "late" });

        Text(await BodyAsync(made), "paymentStatus").ShouldBe("refunded");
        (await MailAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Two_refunds_at_the_same_moment_never_give_back_more_than_was_paid()
    {
        var etag = await ETagAsync();
        var body = new { kind = "amount", amount = Usd(2000), reason = "late" };

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RefundAsync(body, etag)));
        using var blind = await RefundAsync(body, "");
        using var unkeyed = await RefundAsync(body, key: "");

        var bodies = await Task.WhenAll(answers.Select(async answer => $"{answer.StatusCode} {await answer.Content.ReadAsStringAsync(Ct)}"));
        answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(1, string.Join('\n', bodies));
        answers.Count(answer => answer.StatusCode == HttpStatusCode.PreconditionFailed).ShouldBe(4, string.Join('\n', bodies));
        blind.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        unkeyed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await SavedAsync()).RefundedMinor.ShouldBe(2000);
        _gateway.Calls.Count.ShouldBe(1);
    }

    /// <summary>The order and its refunds are read one after the other, so another refund can come between them.</summary>
    [Theory]
    [InlineData("/refunds")]
    [InlineData("/refunds/preview")]
    public async Task A_refund_made_while_the_order_is_read_is_a_change_and_not_too_much_asked(string path)
    {
        var etag = await ETagAsync();
        var body = new { kind = "amount", amount = Usd(2000), reason = "late" };
        // The first read is for the answer, the second one decides.
        _meanwhile.Before("FROM [app].[Refund] ", time: 2, async () => (await RefundAsync(body, etag)).StatusCode.ShouldBe(HttpStatusCode.OK));

        using var late = await RefundAsync(body, etag, path: path);

        _meanwhile.Ran.ShouldBeTrue();
        late.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed, await late.Content.ReadAsStringAsync(Ct));
        (await SavedAsync()).RefundedMinor.ShouldBe(2000);
    }

    [Fact]
    public async Task The_same_request_sent_twice_is_one_refund()
    {
        var (etag, key) = (await ETagAsync(), Guid.NewGuid().ToString());
        var body = new { kind = "amount", amount = Usd(500), reason = "late" };

        using var first = await RefundAsync(body, etag, key: key);
        using var second = await RefundAsync(body, etag, key: key);

        (first.StatusCode, second.StatusCode).ShouldBe((HttpStatusCode.OK, HttpStatusCode.OK));
        (await second.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));
        (await SavedAsync()).Refunds.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_customer_gets_a_credit_receipt_with_the_tax_reversed()
    {
        (await RefundAsync(new { kind = "lines", lines = new[] { new { lineId = _line, quantity = 1 } }, tip = Usd(100), reason = "quality", note = "Cold" })).Dispose();

        var mail = (await MailAsync()).ShouldHaveSingleItem();
        mail.To.ShouldBe("ana@example.test");
        mail.TextBody.ShouldContain("Credit receipt");
        mail.TextBody.ShouldContain("1 x Burger: -15.50");
        mail.TextBody.ShouldContain("-1.28");
        mail.TextBody.ShouldContain("Tip: -1.00");
        mail.TextBody.ShouldContain("Total given back: -17.78 USD");
        mail.TextBody.ShouldContain("your visa card ending in 4242");
        mail.TextBody.ShouldNotContain("Cold");
    }

    [Fact]
    public async Task The_audit_log_says_who_gave_what_and_why_without_the_note()
    {
        (await RefundAsync(new { kind = "amount", amount = Usd(500), reason = "customerRequest", note = "Ana called" })).Dispose();

        var entry = await InTenantAsync(db => db.AuditLog.SingleAsync(row => row.Action == "order.refunded", Ct));
        (entry.EntityKey, entry.Reason, entry.ActorType, entry.ActorId).ShouldBe((_order.ToString("D"), "CustomerRequest", ActorType.StaffMember, _owner));
        entry.Changes.ShouldNotBeNull().ShouldContain("500");
        (await InTenantAsync(db => db.AuditLog.Where(row => row.Changes != null && row.Changes.Contains("Ana called")).CountAsync(Ct))).ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"reason":"late"}""", "Kind")]
    [InlineData("""{"kind":"full"}""", "Reason")]
    [InlineData("""{"kind":"full","reason":"unusedPayment"}""", "Reason")]
    [InlineData("""{"kind":"full","reason":"late","tip":{"amount":1,"currency":"USD"}}""", "Tip")]
    [InlineData("""{"kind":"full","reason":"late","amount":{"amount":1,"currency":"USD"}}""", "Amount")]
    [InlineData("""{"kind":"lines","reason":"late"}""", "Lines")]
    [InlineData("""{"kind":"lines","reason":"late","lines":[null]}""", "Lines")]
    [InlineData("""{"kind":"lines","reason":"late","lines":[{"lineId":"LINE","quantity":3}]}""", "Lines")]
    [InlineData("""{"kind":"lines","reason":"late","lines":[{"lineId":"LINE","quantity":0}]}""", "Lines")]
    [InlineData("""{"kind":"lines","reason":"late","lines":[{"lineId":"LINE","quantity":1},{"lineId":"LINE","quantity":1}]}""", "Lines")]
    [InlineData("""{"kind":"lines","reason":"late","lines":[{"lineId":"6f9f4f8e-0000-4000-8000-000000000001","quantity":1}]}""", "Lines")]
    [InlineData("""{"kind":"amount","reason":"late"}""", "Amount")]
    [InlineData("""{"kind":"amount","reason":"late","amount":{"amount":0,"currency":"USD"}}""", "Amount")]
    [InlineData("""{"kind":"amount","reason":"late","amount":{"amount":100,"currency":"AUD"}}""", "Amount")]
    [InlineData("""{"kind":"amount","reason":"late","amount":{"amount":3357,"currency":"USD"}}""", "Amount")]
    [InlineData("""{"kind":"amount","reason":"late","tip":{"amount":301,"currency":"USD"}}""", "Tip")]
    [InlineData("""{"kind":"amount","reason":"late","amount":{"amount":100,"currency":"USD"},"cancelOrder":true}""", "CancelOrder")]
    [InlineData("""{"kind":"full","reason":"late","note":"Two\nlines"}""", "Note")]
    public async Task What_is_wrong_is_named_by_field(string body, string field)
    {
        using var refused = await RefundAsync(JsonDocument.Parse(body.Replace("LINE", _line.ToString(), StringComparison.Ordinal)).RootElement);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync(Ct));
        (await BodyAsync(refused)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
        (await SavedAsync()).Refunds.ShouldBeEmpty();
        _gateway.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("full", "late,other")]
    [InlineData("lines,amount", "late")]
    public async Task A_list_of_names_is_neither_a_kind_nor_a_reason(string kind, string reason)
    {
        using var refused = await RefundAsync(new { kind, reason });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.BadRequest, "request.malformed_json");
        (await SavedAsync()).Refunds.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unpaid_order_and_one_that_is_given_back_have_nothing_left()
    {
        (await RefundAsync(new { kind = "full", reason = "late" })).Dispose();
        using var twice = await RefundAsync(new { kind = "full", reason = "late" });
        using var next = await PlaceAsync();
        var unpaid = await InTenantAsync(db => db.Orders.Where(order => order.PaymentStatus == PaymentStatus.Unpaid).Select(order => order.Id).SingleAsync(Ct));
        using var early = await RefundAsync(new { kind = "full", reason = "late" }, order: unpaid);

        twice.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await BodyAsync(twice);
        (Text(problem, "code"), Text(problem.GetProperty("order"), "status")).ShouldBe(("order.not_refundable", "paid"));
        await ProblemResponse.ShouldBeAsync(early, HttpStatusCode.Conflict, "order.not_refundable");
    }

    [Fact]
    public async Task A_payment_another_provider_took_is_not_sent_to_this_one()
    {
        _gateway.Provider = PaymentProviders.Stripe;

        using var refused = await RefundAsync(new { kind = "full", reason = "late" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "order.not_refundable");
        (await SavedAsync()).RefundedMinor.ShouldBe(0);
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Giving_money_back_needs_its_permission_in_the_orders_store()
    {
        using var reader = await MemberAsync(_store, Permissions.Orders.Read, Permissions.Orders.Manage, Permissions.Orders.Discount);
        using var giver = await MemberAsync(_store, Permissions.Orders.Read, Permissions.Orders.Refund);
        await TenantRows.AddStoreAsync(sql, _tenant, "boston");
        var other = await InTenantAsync(db => db.Stores.Where(store => store.Slug == "boston").Select(store => store.Id).SingleAsync(Ct));
        using var elsewhere = await MemberAsync(other, Permissions.Orders.Read, Permissions.Orders.Refund);
        var body = new { kind = "amount", amount = Usd(100), reason = "late" };

        using var refused = await RefundAsync(body, browser: reader);
        using var unseen = await RefundAsync(body, browser: elsewhere);
        var (seenByReader, seenByGiver) = (await OrderAsync(reader), await OrderAsync(giver));
        using var given = await RefundAsync(body, browser: giver);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, "permission.denied");
        unseen.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
        (seenByReader.GetProperty("canRefund").GetBoolean(), seenByGiver.GetProperty("canRefund").GetBoolean()).ShouldBe((false, true));
    }

    [Fact]
    public async Task A_note_other_visitors_can_read_is_filtered()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var refused = await RefundAsync(new { kind = "full", reason = "late", note = "See https://example.test" });
        using var given = await RefundAsync(new { kind = "full", reason = "late", note = "The courier got lost" });

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Support_never_gives_money_back_even_when_changes_are_allowed()
    {
        var email = SignInRows.NewEmail("staff");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        using var admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Ticket 2002" }, Ct);
        var session = (await BodyAsync(started)).GetProperty("id").GetGuid();
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var code = new Uri(Text(await BodyAsync(handoff), "url")!).Fragment["#code=".Length..];
        using var support = SignInRows.Browser(_api, _host);
        (await support.PostAsJsonAsync("/api/auth/support", new { code }, Ct)).Dispose();
        (await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct)).Dispose();

        using var refused = await RefundAsync(new { kind = "full", reason = "late" }, browser: support);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await OrderAsync(support)).GetProperty("canRefund").GetBoolean().ShouldBeFalse();
        (await SavedAsync()).Refunds.ShouldBeEmpty();
    }

    [Fact]
    public async Task Money_for_an_order_that_ended_goes_back_by_itself()
    {
        var late = await PaidLateAsync();

        await RunJobAsync(after: TimeSpan.FromMinutes(2));

        var order = await InTenantAsync(db => db.Orders.Include(row => row.Payments).Include(row => row.Refunds).SingleAsync(row => row.Id == late, Ct));
        (order.Status, order.PaymentStatus, order.RefundedMinor, order.Payments[0].Status).ShouldBe((OrderStatus.Cancelled, PaymentStatus.Unpaid, 0, PaymentState.Unused));
        var refund = order.Refunds.ShouldHaveSingleItem();
        (refund.Status, refund.Reason, refund.AmountMinor).ShouldBe((RefundStatus.Succeeded, RefundReason.UnusedPayment, 3356));
        _gateway.Calls.ShouldContain($"refund {refund.Id:N} 3356 USD");
        (await MailAsync()).ShouldHaveSingleItem().TextBody.ShouldContain("came when the order no longer needed it");
    }

    [Fact]
    public async Task Money_the_provider_refuses_to_send_back_for_an_order_that_ended_is_left_to_staff()
    {
        var late = await PaidLateAsync();
        _gateway.RefundFails = PaymentFailure.Refused;

        await RunJobAsync(after: TimeSpan.FromMinutes(2));
        _gateway.RefundFails = null;
        await RunJobAsync(after: TimeSpan.FromMinutes(4));

        var order = await InTenantAsync(db => db.Orders.Include(row => row.Payments).Include(row => row.Refunds).SingleAsync(row => row.Id == late, Ct));
        (order.Payments[0].Status, order.RefundedMinor).ShouldBe((PaymentState.Unused, 0));
        var refund = order.Refunds.ShouldHaveSingleItem();
        refund.Status.ShouldBe(RefundStatus.Failed);
        _gateway.Calls.ShouldNotContain(call => call.StartsWith("refund", StringComparison.Ordinal), "a refusal is final");
        (await MailAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task One_refund_that_cannot_be_sent_does_not_hold_up_the_others()
    {
        await PaidLateAsync();
        await PaidLateAsync();
        var ids = await InTenantAsync(db => db.Set<Refund>().OrderBy(refund => refund.CreatedAtUtc).Select(refund => refund.Id).ToListAsync(Ct));
        _gateway.BreaksOn = ids[0];

        await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync(after: TimeSpan.FromMinutes(2)));

        var refunds = await InTenantAsync(db => db.Set<Refund>().ToDictionaryAsync(refund => refund.Id, refund => refund.Status, Ct));
        (refunds[ids[0]], refunds[ids[1]]).ShouldBe((RefundStatus.Pending, RefundStatus.Succeeded));
    }

    /// <summary>An order that was paid after it had ended.</summary>
    private async Task<Guid> PaidLateAsync()
    {
        using var placed = await PlaceAsync();
        var late = await InTenantAsync(async db =>
        {
            var order = await db.Orders.AsTracking().Include(row => row.Payments).SingleAsync(row => row.Status == OrderStatus.AwaitingPayment, Ct);
            order.CancelUnpaid(DateTime.UtcNow, ActorType.System);
            await db.SaveChangesAsync(Ct);
            return order;
        });
        await HappenedAsync(new PaymentSucceeded($"evt_{late.Id:N}", late.Payments[0].ProviderPaymentId!, _tenant, late.Id, 3356, "USD", DateTime.UtcNow));
        return late.Id;
    }

    private static object Usd(long minor) => new { amount = minor, currency = "USD" };

    private static string? Text(JsonElement body, string name) => body.GetProperty(name).GetString();

    private static long Minor(JsonElement body, string name) => body.GetProperty(name).GetProperty("amount").GetInt64();

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private async Task<HttpResponseMessage> PlaceAsync(object[]? lines = null, long total = 3356)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/storefront/austin/orders")
        {
            Content = JsonContent.Create(new
            {
                cart = new { orderType = "pickup", lines = lines ?? [new { menuItemId = _burger, quantity = 2, optionIds = Array.Empty<Guid>() }] },
                total = Usd(total),
                contact = new { name = "Ana Reyes", email = "ana@example.test", phone = "(312) 555-0101" },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await _visitor.SendAsync(request, Ct);
    }

    private string UrlOf(Guid order) => $"/api/backoffice/stores/{_store}/orders/{order}";

    private async Task<string> ETagAsync(Guid? order = null)
    {
        using var response = await _staff.GetAsync(UrlOf(order ?? _order), Ct);
        return Text(await BodyAsync(response), "etag")!;
    }

    /// <param name="body">The request.</param>
    /// <param name="etag">What to send in If-Match: the order's own when left out, nothing when empty.</param>
    /// <param name="browser">Who sends it; the owner when left out.</param>
    /// <param name="key">The idempotency key: a new one when left out, none when empty.</param>
    /// <param name="order">The order; the paid one when left out.</param>
    /// <param name="path">Where it goes, after the order's own address.</param>
    private async Task<HttpResponseMessage> RefundAsync(
        object body, string? etag = null, HttpClient? browser = null, string? key = null, Guid? order = null, string path = "/refunds")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{UrlOf(order ?? _order)}{path}") { Content = JsonContent.Create(body) };
        etag ??= await ETagAsync(order);
        if (etag.Length > 0)
        {
            request.Headers.Add("If-Match", etag);
        }

        key ??= Guid.NewGuid().ToString();
        if (key.Length > 0)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await (browser ?? _staff).SendAsync(request, Ct);
    }

    private Task<HttpResponseMessage> PreviewAsync(object body, string? etag = null, HttpClient? browser = null) =>
        RefundAsync(body, etag, browser, key: "", path: "/refunds/preview");

    private async Task<JsonElement> OrderAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(UrlOf(_order), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private Task<Order> SavedAsync() => InTenantAsync(db => db.Orders
        .Include(order => order.Payments)
        .Include(order => order.Lines)
        .Include(order => order.Refunds.OrderBy(refund => refund.CreatedAtUtc)).ThenInclude(refund => refund.Lines).ThenInclude(line => line.Taxes)
        .AsSplitQuery().OrderBy(order => order.Number).FirstAsync(Ct));

    /// <summary>The emails about money that went back.</summary>
    private Task<List<OutgoingEmail>> MailAsync() =>
        InTenantAsync(db => db.OutgoingEmails.Where(mail => mail.Subject.StartsWith("Money back")).ToListAsync(Ct));

    private Task RefundedAsync(Order order, RefundStatus status, string eventId) => HappenedAsync(new PaymentRefunded(
        eventId, order.Payments[0].ProviderPaymentId!, _tenant, order.Id, order.Refunds[0].Id, $"re_{order.Refunds[0].Id:N}", status));

    private async Task HappenedAsync(PaymentEvent happened)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("payment webhook"));
        await scope.ServiceProvider.GetRequiredService<PaymentEvents>().HandleAsync(
            PaymentProviders.Test, PaymentProviders.Test, happened, ReadOnlyMemory<byte>.Empty, Ct);
    }

    private async Task RunJobAsync(TimeSpan after)
    {
        await using var services = sql.CreateServices(new FakeTimeProvider(DateTimeOffset.UtcNow + after), services =>
        {
            services.AddLogging();
            services.AddSingleton<IPaymentGateway>(_gateway);
            services.AddScoped<AuditContextHolder>();
            services.AddScoped<RefundSettling>();
            services.AddScoped<RefundsJob>();
        }, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System($"job:{nameof(RefundsJob)}"));
        await scope.ServiceProvider.GetRequiredService<RefundsJob>().RunAsync(Ct);
    }

    private Task<int> ChangeAsync(Action<Order> change) => InTenantAsync(async db =>
    {
        change(await db.Orders.AsTracking().Include(order => order.Payments).SingleAsync(Ct));
        return await db.SaveChangesAsync(Ct);
    });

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

    /// <summary>Does something once, right before the API runs a statement.</summary>
    private sealed class Meanwhile : DbCommandInterceptor
    {
        private (string Statement, int Time, Func<Task> Work)? _next;

        public bool Ran { get; private set; }

        public void Before(string statement, int time, Func<Task> work) => _next = (statement, time, work);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (_next is { } next && command.CommandText.Contains(next.Statement, StringComparison.Ordinal))
            {
                if (next.Time > 1)
                {
                    _next = next with { Time = next.Time - 1 };
                    return result;
                }

                _next = null;
                await next.Work();
                Ran = true;
            }

            return result;
        }
    }
}
