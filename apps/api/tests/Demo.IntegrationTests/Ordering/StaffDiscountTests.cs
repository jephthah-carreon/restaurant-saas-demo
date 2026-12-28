using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Features.Payments;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Ordering;

/// <summary>Staff take something off an order that isn't paid yet (D1.10).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StaffDiscountTests(SqlServerFixture sql) : IAsyncLifetime
{
    /// <summary>Two burgers of 15.50 with 8.25% tax.</summary>
    private const long Total = 3356;

    private readonly string _host = $"c-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly ScriptedGateway _gateway = new();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _store;
    private Guid _burger;
    private Guid _owner;
    private Guid _order;
    private string _token = null!;
    private HttpClient _staff = null!;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "comps");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        _store = await InTenantAsync(db => db.Stores.Select(store => store.Id).SingleAsync(Ct));
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<IPaymentGateway>(_gateway)));
        var email = SignInRows.NewEmail("owner");
        _owner = await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        _staff = await SignedInAsync(email);
        _visitor = SignInRows.Browser(_api, _host);
        using var placed = await PlaceAsync();
        placed.StatusCode.ShouldBe(HttpStatusCode.Created, await placed.Content.ReadAsStringAsync(Ct));
        _token = Text(await BodyAsync(placed), "token")!;
        _order = await InTenantAsync(db => db.Orders.Select(order => order.Id).SingleAsync(Ct));
        _gateway.Calls.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        _staff.Dispose();
        _visitor.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task The_customer_pays_the_new_total_with_a_new_payment()
    {
        var old = (await SavedAsync()).Payments[0].ProviderPaymentId;

        using var given = await DiscountAsync(new { percent = 20, reason = "  Waited too long " });

        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
        var body = await BodyAsync(given);
        given.Headers.ETag!.ToString().ShouldBe(Text(body, "etag"));
        (Minor(body, "discount"), Minor(body, "tax"), Minor(body, "total")).ShouldBe((620, 205, 2685));
        var discount = body.GetProperty("discounts").EnumerateArray().ShouldHaveSingleItem();
        (Text(discount, "kind"), Text(discount, "reason"), Minor(discount, "amount")).ShouldBe(("comp", "Waited too long", 620));
        var order = await SavedAsync();
        order.Status.ShouldBe(OrderStatus.AwaitingPayment);
        order.Payments.Select(payment => (payment.AmountMinor, payment.Status)).ShouldBe([(Total, PaymentState.Cancelled), (2685, PaymentState.Pending)]);
        order.Payments[1].ProviderPaymentId.ShouldBe($"pi_{order.Payments[1].Id:N}");
        order.Discounts.ShouldHaveSingleItem().MembershipId.ShouldBe(_owner);
        _gateway.Calls.ShouldBe(["start 2685 USD", $"cancel {old}"]);
        using var tracked = await _visitor.PostAsJsonAsync("/api/storefront/orders/tracking", new { token = _token }, Ct);
        var seen = await BodyAsync(tracked);
        seen.GetRawText().ShouldNotContain("Waited");
        (Minor(seen, "staffDiscount"), Minor(seen, "total")).ShouldBe((620, 2685));
    }

    [Fact]
    public async Task The_audit_log_says_who_gave_what_and_why()
    {
        (await DiscountAsync(new { amountOff = Usd(500), reason = "Cold food" })).Dispose();

        var entry = await InTenantAsync(db => db.AuditLog.SingleAsync(row => row.Action == "order.discounted", Ct));
        (entry.EntityType, entry.EntityKey, entry.Reason, entry.ActorType, entry.ActorId).ShouldBe(("Order", _order.ToString("D"), "Cold food", ActorType.StaffMember, _owner));
        entry.Changes.ShouldNotBeNull().ShouldContain("500");
    }

    [Fact]
    public async Task A_second_discount_comes_off_what_is_left()
    {
        (await DiscountAsync(new { amountOff = Usd(1100), reason = "Cold food" })).Dispose();

        using var second = await DiscountAsync(new { percent = 50, reason = "Still cold" });

        Minor(await BodyAsync(second), "discount").ShouldBe(1100 + 1000);
        (await SavedAsync()).Payments.Select(payment => payment.Status).ShouldBe([PaymentState.Cancelled, PaymentState.Cancelled, PaymentState.Pending]);
    }

    [Theory]
    [InlineData(null, null, "Late", "Percent")]
    [InlineData(10, 100, "Late", "Percent")]
    [InlineData(0, null, "Late", "Percent")]
    [InlineData(101, null, "Late", "Percent")]
    [InlineData(null, 0, "Late", "AmountOff")]
    [InlineData(null, 3101, "Late", "AmountOff")]
    [InlineData(10, null, null, "Reason")]
    [InlineData(10, null, "  ", "Reason")]
    [InlineData(10, null, "Two\nlines", "Reason")]
    public async Task What_is_wrong_is_named_by_field(int? percent, int? amount, string? reason, string field)
    {
        using var refused = await DiscountAsync(new { percent, amountOff = amount is null ? null : Usd(amount.Value), reason });

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync(Ct));
        (await BodyAsync(refused)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
        await NothingHappenedAsync();
    }

    [Fact]
    public async Task A_reason_has_up_to_160_characters_and_an_amount_the_orders_currency()
    {
        using var refused = await DiscountAsync(new { amountOff = new { amount = 100, currency = "AUD" }, reason = new string('x', 161) });

        (await BodyAsync(refused)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["AmountOff", "Reason"], ignoreOrder: true);
        using var given = await DiscountAsync(new { percent = 1, reason = new string('x', 160) });
        given.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(99)]
    public async Task Enough_for_a_card_must_be_left_to_pay(int percent)
    {
        using var refused = await DiscountAsync(new { percent, reason = "On the house" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "checkout.total_too_small");
        await NothingHappenedAsync();
    }

    [Fact]
    public async Task An_amount_the_provider_finds_too_small_changes_nothing()
    {
        _gateway.StartFails = PaymentFailure.AmountTooSmall;

        using var refused = await DiscountAsync(new { percent = 99, reason = "Nearly free" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "checkout.total_too_small");
        await NothingHappenedAsync();
    }

    [Fact]
    public async Task Nothing_changes_when_the_payment_provider_does_not_answer()
    {
        _gateway.StartFails = PaymentFailure.Unknown;
        using var notStarted = await DiscountAsync(new { percent = 10, reason = "Late" });
        _gateway.StartFails = null;
        _gateway.CancelFails = PaymentFailure.Unknown;
        using var notCancelled = await DiscountAsync(new { percent = 10, reason = "Late" });

        await ProblemResponse.ShouldBeAsync(notStarted, HttpStatusCode.ServiceUnavailable, "checkout.payment_unavailable");
        await ProblemResponse.ShouldBeAsync(notCancelled, HttpStatusCode.ServiceUnavailable, "checkout.payment_unavailable");
        (await SavedAsync()).TotalMinor.ShouldBe(Total);
    }

    [Theory]
    [InlineData(PaymentState.Processing)]
    [InlineData(PaymentState.Succeeded)]
    public async Task An_order_the_customer_is_paying_keeps_its_price(PaymentState theirs)
    {
        _gateway.Cancelling = theirs;

        using var refused = await DiscountAsync(new { percent = 10, reason = "Late" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "order.payment_started");
        var order = await SavedAsync();
        (order.TotalMinor, order.Payments.Count, order.Payments[0].Status).ShouldBe((Total, 1, PaymentState.Pending));
    }

    [Theory]
    [InlineData(PaymentState.Pending, null, HttpStatusCode.OK)]
    [InlineData(PaymentState.Processing, null, HttpStatusCode.Conflict)]
    [InlineData(PaymentState.Pending, PaymentFailure.Unknown, HttpStatusCode.ServiceUnavailable)]
    public async Task A_payment_last_heard_of_as_under_way_is_asked_about_first(PaymentState now, PaymentFailure? fails, HttpStatusCode expected)
    {
        await InTenantAsync(async db =>
        {
            (await db.Set<Payment>().AsTracking().SingleAsync(Ct)).Status = PaymentState.Processing;
            return await db.SaveChangesAsync(Ct);
        });
        (_gateway.Finding, _gateway.FindFails) = (now, fails);

        using var answer = await DiscountAsync(new { percent = 10, reason = "Late" });

        answer.StatusCode.ShouldBe(expected);
        _gateway.Calls.Any(call => call.StartsWith("cancel", StringComparison.Ordinal)).ShouldBe(expected == HttpStatusCode.OK, "a bank's payment under way isn't stopped");
    }

    [Fact]
    public async Task Only_the_new_payment_pays_the_order()
    {
        (await DiscountAsync(new { percent = 20, reason = "Late" })).Dispose();
        var payments = (await SavedAsync()).Payments;

        await PaidAsync(payments[0]);
        var afterOld = await SavedAsync();
        await PaidAsync(payments[1]);

        (afterOld.Status, afterOld.Payments[0].Status).ShouldBe((OrderStatus.AwaitingPayment, PaymentState.Unused));
        (await SavedAsync()).Status.ShouldBe(OrderStatus.Paid);
        var back = await InTenantAsync(db => db.Orders.SelectMany(order => order.Refunds).SingleAsync(Ct));
        (back.PaymentId, back.AmountMinor, back.Reason, back.Status).ShouldBe((payments[0].Id, Total, RefundReason.UnusedPayment, RefundStatus.Pending));
    }

    [Fact]
    public async Task An_order_that_ends_at_that_moment_gets_no_discount_and_leaves_no_payment_open()
    {
        _gateway.WhileCancelling = async () =>
        {
            if ((await SavedAsync()).Status == OrderStatus.AwaitingPayment)
            {
                await ChangeAsync(order => order.CancelUnpaid(DateTime.UtcNow, ActorType.System));
            }
        };

        using var refused = await DiscountAsync(new { percent = 10, reason = "Late" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "order.moved");
        var order = await SavedAsync();
        (order.TotalMinor, order.Discounts.Count).ShouldBe((Total, 0));
        _gateway.Calls.Count(call => call.StartsWith("cancel", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task A_discount_that_failed_halfway_can_be_given_again()
    {
        _gateway.WhileCancelling = async () =>
        {
            _gateway.StartFails = PaymentFailure.Unknown;
            await ChangeAsync(order => order.Instructions = "No onions");
        };
        using var failed = await DiscountAsync(new { percent = 20, reason = "Late" });
        (_gateway.WhileCancelling, _gateway.StartFails) = (null, null);

        using var given = await DiscountAsync(new { percent = 20, reason = "Late" });

        await ProblemResponse.ShouldBeAsync(failed, HttpStatusCode.ServiceUnavailable, "checkout.payment_unavailable");
        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
        (await SavedAsync()).TotalMinor.ShouldBe(2685);
    }

    [Fact]
    public async Task A_paid_order_keeps_its_price()
    {
        await ChangeAsync(order =>
        {
            order.Payments[0].Status = PaymentState.Succeeded;
            order.MarkPaid(DateTime.UtcNow, ActorType.System);
        });

        using var refused = await DiscountAsync(new { percent = 10, reason = "Late" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "order.moved");
        (await SavedAsync()).TotalMinor.ShouldBe(Total);
        _gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_double_click_gives_one_discount()
    {
        var etag = await ETagAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DiscountAsync(new { percent = 10, reason = "Late" }, etag)));
        using var late = await DiscountAsync(new { percent = 10, reason = "Late" }, etag);
        using var blind = await DiscountAsync(new { percent = 10, reason = "Late" }, "");

        answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        answers.Count(answer => answer.StatusCode == HttpStatusCode.PreconditionFailed).ShouldBe(3);
        await ProblemResponse.ShouldBeAsync(late, HttpStatusCode.PreconditionFailed, "request.precondition_failed");
        blind.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        var order = await SavedAsync();
        order.Discounts.Count.ShouldBe(1);
        order.Payments.Count(payment => payment.Status == PaymentState.Pending).ShouldBe(1);
        order.Payments.Single(payment => payment.Status == PaymentState.Pending).AmountMinor.ShouldBe(order.TotalMinor);
    }

    [Fact]
    public async Task Something_else_changing_at_that_moment_doesnt_lose_the_discount()
    {
        _gateway.WhileCancelling = () => ChangeAsync(order => order.Instructions = "No onions");

        using var given = await DiscountAsync(new { percent = 20, reason = "Late" });

        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
        var order = await SavedAsync();
        (order.Instructions, order.TotalMinor, order.Discounts.Count).ShouldBe(("No onions", 2685, 1));
        order.Payments.Single(payment => payment.Status == PaymentState.Pending).AmountMinor.ShouldBe(2685);
    }

    [Fact]
    public async Task Giving_one_needs_its_permission_in_the_orders_store()
    {
        using var reader = await MemberAsync(_store, Permissions.Orders.Read, Permissions.Orders.Manage);
        using var giver = await MemberAsync(_store, Permissions.Orders.Read, Permissions.Orders.Discount);
        await TenantRows.AddStoreAsync(sql, _tenant, "boston");
        var other = await InTenantAsync(db => db.Stores.Where(store => store.Slug == "boston").Select(store => store.Id).SingleAsync(Ct));
        using var elsewhere = await MemberAsync(other, Permissions.Orders.Read, Permissions.Orders.Discount);
        var body = new { percent = 10, reason = "Late" };

        using var refused = await DiscountAsync(body, browser: reader);
        using var unseen = await DiscountAsync(body, browser: elsewhere);
        var (seenByReader, seenByGiver) = (await OrderAsync(reader), await OrderAsync(giver));
        using var given = await DiscountAsync(body, browser: giver);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, "permission.denied");
        unseen.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        given.StatusCode.ShouldBe(HttpStatusCode.OK);
        (seenByReader.GetProperty("canDiscount").GetBoolean(), seenByGiver.GetProperty("canDiscount").GetBoolean()).ShouldBe((false, true));
        await ChangeAsync(order => order.CancelUnpaid(DateTime.UtcNow, ActorType.System));
        (await OrderAsync(giver)).GetProperty("canDiscount").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_reason_other_visitors_can_read_is_filtered()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var refused = await DiscountAsync(new { percent = 10, reason = "See https://example.test" });
        using var given = await DiscountAsync(new { percent = 10, reason = "The kitchen was busy and the order took longer than we promised" });

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Support_gives_one_only_once_changes_are_allowed()
    {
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

        var before = await OrderAsync(support);
        using var refused = await DiscountAsync(new { percent = 10, reason = "Late" }, browser: support);
        (await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct)).Dispose();
        using var given = await DiscountAsync(new { percent = 10, reason = "Late" }, browser: support);

        before.GetProperty("canDiscount").GetBoolean().ShouldBeFalse();
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        given.StatusCode.ShouldBe(HttpStatusCode.OK, await given.Content.ReadAsStringAsync(Ct));
        (await SavedAsync()).Discounts.ShouldHaveSingleItem().MembershipId.ShouldBeNull();
        (await InTenantAsync(db => db.AuditLog.SingleAsync(row => row.Action == "order.discounted", Ct))).ActorType.ShouldBe(ActorType.PlatformStaff);
    }

    private static object Usd(long minor) => new { amount = minor, currency = "USD" };

    private static string? Text(JsonElement body, string name) => body.GetProperty(name).GetString();

    private static long Minor(JsonElement body, string name) => body.GetProperty(name).GetProperty("amount").GetInt64();

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private async Task NothingHappenedAsync()
    {
        var order = await SavedAsync();
        (order.TotalMinor, order.Discounts.Count, order.Payments.Count).ShouldBe((Total, 0, 1));
        _gateway.Calls.ShouldBeEmpty();
    }

    private async Task<HttpResponseMessage> PlaceAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/storefront/austin/orders")
        {
            Content = JsonContent.Create(new
            {
                cart = new { orderType = "pickup", lines = new[] { new { menuItemId = _burger, quantity = 2, optionIds = Array.Empty<Guid>() } } },
                total = Usd(Total),
                contact = new { name = "Ana Reyes", email = "ana@example.test", phone = "(312) 555-0101" },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await _visitor.SendAsync(request, Ct);
    }

    private string Url => $"/api/backoffice/stores/{_store}/orders/{_order}";

    private async Task<string> ETagAsync() => Text(await OrderAsync(_staff), "etag")!;

    /// <param name="body">The request.</param>
    /// <param name="etag">What to send in If-Match: the order's own when left out, nothing when empty.</param>
    /// <param name="browser">Who sends it; the owner when left out.</param>
    private async Task<HttpResponseMessage> DiscountAsync(object body, string? etag = null, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Url}/discounts") { Content = JsonContent.Create(body) };
        etag ??= await ETagAsync();
        if (etag.Length > 0)
        {
            request.Headers.Add("If-Match", etag);
        }

        return await (browser ?? _staff).SendAsync(request, Ct);
    }

    private async Task<JsonElement> OrderAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(Url, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private Task<Order> SavedAsync() => InTenantAsync(db => db.Orders
        .Include(order => order.Payments.OrderBy(payment => payment.CreatedAtUtc)).Include(order => order.Discounts).AsSplitQuery().SingleAsync(Ct));

    private async Task PaidAsync(Payment payment)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("payment webhook"));
        await scope.ServiceProvider.GetRequiredService<PaymentEvents>().HandleAsync(
            payment.Provider,
            payment.Provider,
            new PaymentSucceeded($"evt_{Guid.NewGuid():N}", payment.ProviderPaymentId!, _tenant, _order, payment.AmountMinor, "USD", DateTime.UtcNow),
            ReadOnlyMemory<byte>.Empty,
            Ct);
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
}
