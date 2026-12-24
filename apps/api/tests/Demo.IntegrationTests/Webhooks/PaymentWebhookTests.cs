using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Messaging;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Checkout;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Messaging;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.IntegrationTests.Webhooks;

/// <summary>What Stripe says about a payment, and what becomes of the order (D5.6, D10.3 (4)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PaymentWebhookTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string UsSecret = "whsec_test_us";
    private const string AuSecret = "whsec_test_au";
    private const long Total = 1678;

    private readonly string _host = $"w-{Guid.NewGuid():N}.demo.localhost";
    private readonly LogLines _log = new();
    private readonly Interruption _inbox = new();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _burger;
    private HttpClient _visitor = null!;
    private HttpClient _stripe = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "webhooks");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        _api = Api(UsSecret);
        _visitor = SignInRows.Browser(_api, _host);
        _stripe = _api.CreateClient(new() { BaseAddress = new("https://demo.localhost") });
    }

    public async ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        _stripe.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task A_success_marks_the_order_paid_and_counts_it_for_the_customer()
    {
        var order = await PlaceAsync();
        await InTenantAsync(async db =>
        {
            var customer = await db.Customers.AsTracking().SingleAsync(Ct);
            customer.OrderCount.ShouldBe(0);
            (customer.Name, customer.Phone) = ("Old name", "1");
            return await db.SaveChangesAsync(Ct);
        });

        (await SendAsync(Succeeded(order))).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(Charged(order))).ShouldBe(HttpStatusCode.OK);

        var paid = await OrderAsync(order.Id);
        (paid.Status, paid.PaymentStatus).ShouldBe((OrderStatus.Paid, PaymentStatus.Paid));
        var last = paid.History.OrderBy(change => change.AtUtc).Last();
        (last.From, last.To, last.ActorType).ShouldBe((OrderStatus.AwaitingPayment, OrderStatus.Paid, ActorType.System));
        var payment = paid.Payments.ShouldHaveSingleItem();
        (payment.Status, payment.Method, payment.CardBrand, payment.CardLast4).ShouldBe((PaymentState.Succeeded, "card", "visa", "4242"));
        payment.PaidAtUtc.ShouldNotBeNull();
        var customer = await InTenantAsync(db => db.Customers.SingleAsync(Ct));
        (customer.OrderCount, customer.Name, customer.Phone, customer.LastOrderAtUtc).ShouldBe((1, "Ana Reyes", "(312) 555-0101", paid.PlacedAtUtc));
        (await AuditActorsAsync()).ShouldContain("order.updated by stripe");
    }

    [Fact]
    public async Task An_event_sent_again_and_again_is_handled_once()
    {
        var order = await PlaceAsync();
        var success = Succeeded(order);

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SendAsync(success)));
        var later = await SendAsync(success);

        answers.ShouldAllBe(answer => answer == HttpStatusCode.OK);
        later.ShouldBe(HttpStatusCode.OK);
        (await OrderAsync(order.Id)).History.Count(change => change.To == OrderStatus.Paid).ShouldBe(1);
        (await InTenantAsync(db => db.Customers.Select(customer => customer.OrderCount).SingleAsync(Ct))).ShouldBe(1);
        (await InTenantAsync(db => db.ProcessedWebhooks.Select(row => row.Provider + " " + row.ExternalEventId).ToListAsync(Ct)))
            .ShouldBe([$"stripe-us evt_payment_intent.succeeded_{order.ProviderPaymentId}"]);
    }

    [Fact]
    public async Task Events_about_one_payment_at_the_same_moment_all_count_whatever_their_order()
    {
        var order = await PlaceAsync();

        var answers = await Task.WhenAll(
            SendAsync(Charged(order)), SendAsync(Succeeded(order)), SendAsync(About(order, "payment_intent.processing")), SendAsync(About(order, "payment_intent.payment_failed")));
        (await SendAsync(About(order, "payment_intent.payment_failed", id: "evt_late_decline"))).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(About(order, "payment_intent.processing", id: "evt_late_processing"))).ShouldBe(HttpStatusCode.OK);

        answers.ShouldAllBe(answer => answer == HttpStatusCode.OK);
        var paid = await OrderAsync(order.Id);
        paid.Status.ShouldBe(OrderStatus.Paid);
        (paid.Payments[0].Status, paid.Payments[0].CardLast4).ShouldBe((PaymentState.Succeeded, "4242"));
    }

    [Theory]
    [InlineData(Total - 1, "usd")]
    [InlineData(Total, "aud")]
    [InlineData(Total, "jpy")]
    public async Task Another_amount_or_currency_is_flagged_and_stays_off_the_kitchens_board(long received, string currency)
    {
        var order = await PlaceAsync();

        (await SendAsync(Succeeded(order, received, currency))).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(Succeeded(order, id: "evt_second_success"))).ShouldBe(HttpStatusCode.OK);

        var flagged = await OrderAsync(order.Id);
        (flagged.Status, flagged.PaymentStatus).ShouldBe((OrderStatus.AwaitingPayment, PaymentStatus.Unpaid));
        flagged.Payments[0].Status.ShouldBe(PaymentState.Mismatched);
        flagged.Payments[0].PaidAtUtc.ShouldNotBeNull();
        _log.Text.ShouldContain($"Order {order.Id} was paid {received} {currency.ToUpperInvariant()} where {Total} USD was asked");
        (await InTenantAsync(db => db.Customers.Select(customer => customer.OrderCount).SingleAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task A_declined_card_leaves_the_order_waiting_for_another_try()
    {
        var order = await PlaceAsync();

        (await SendAsync(About(order, "payment_intent.processing"))).ShouldBe(HttpStatusCode.OK);
        (await OrderAsync(order.Id)).Payments[0].Status.ShouldBe(PaymentState.Processing);
        (await SendAsync(About(order, "payment_intent.payment_failed"))).ShouldBe(HttpStatusCode.OK);

        var waiting = await OrderAsync(order.Id);
        (waiting.Status, waiting.Payments[0].Status).ShouldBe((OrderStatus.AwaitingPayment, PaymentState.Pending));
        (await SendAsync(Succeeded(order))).ShouldBe(HttpStatusCode.OK);
        (await OrderAsync(order.Id)).Status.ShouldBe(OrderStatus.Paid);
    }

    [Fact]
    public async Task Money_that_lands_on_a_cancelled_order_is_recorded_and_the_order_stays_cancelled()
    {
        var order = await PlaceAsync();
        await InTenantAsync(async db =>
        {
            (await db.Orders.AsTracking().Include(row => row.Payments).SingleAsync(Ct)).CancelUnpaid(DateTime.UtcNow, ActorType.System);
            return await db.SaveChangesAsync(Ct);
        });

        (await SendAsync(Succeeded(order))).ShouldBe(HttpStatusCode.OK);

        var late = await OrderAsync(order.Id);
        (late.Status, late.PaymentStatus, late.Payments[0].Status).ShouldBe((OrderStatus.Cancelled, PaymentStatus.Unpaid, PaymentState.Unused));
        var refund = late.Refunds.ShouldHaveSingleItem();
        (refund.AmountMinor, refund.Reason, refund.Status, refund.PaymentId).ShouldBe((Total, RefundReason.UnusedPayment, RefundStatus.Pending, late.Payments[0].Id));
        refund.LocalHour.ShouldBe((await InTenantAsync(db => db.Stores.SingleAsync(Ct))).TradingDayAt(refund.CreatedAtUtc).LocalHour);
    }

    [Fact]
    public async Task What_stripe_says_of_a_refund_settles_it()
    {
        var order = await PlaceAsync();
        (await SendAsync(Succeeded(order))).ShouldBe(HttpStatusCode.OK);
        var refund = await InTenantAsync(async db =>
        {
            var paid = await db.Orders.AsTracking().Include(row => row.Payments).Include(row => row.Refunds).SingleAsync(Ct);
            var added = new Refund { PaymentId = paid.Payments[0].Id, AmountMinor = Total, Reason = RefundReason.Late, BusinessDate = paid.BusinessDate, LocalHour = paid.LocalHour };
            paid.GiveBack(added);
            await db.SaveChangesAsync(Ct);
            return added.Id;
        });

        (await SendAsync(Refunded(order, refund, "refund.created", "pending"))).ShouldBe(HttpStatusCode.OK);
        var waiting = await OrderAsync(order.Id);
        (await SendAsync(Refunded(order, refund, "refund.updated", "succeeded"))).ShouldBe(HttpStatusCode.OK);
        var through = await OrderAsync(order.Id);
        (await SendAsync(Refunded(order, refund, "refund.failed", "failed"))).ShouldBe(HttpStatusCode.OK);
        var failed = await OrderAsync(order.Id);

        (waiting.Refunds[0].ProviderRefundId, waiting.PaymentStatus).ShouldBe(("re_1", PaymentStatus.Paid));
        (through.Refunds[0].Status, through.PaymentStatus).ShouldBe((RefundStatus.Succeeded, PaymentStatus.Refunded));
        (failed.Refunds[0].Status, failed.PaymentStatus, failed.RefundedMinor).ShouldBe((RefundStatus.Failed, PaymentStatus.Paid, 0));
    }

    [Fact]
    public async Task A_refund_made_at_stripe_itself_is_logged_and_left_alone()
    {
        var order = await PlaceAsync();
        (await SendAsync(Succeeded(order))).ShouldBe(HttpStatusCode.OK);

        (await SendAsync(Refunded(order, null, "refund.created", "succeeded"))).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(Refunded(order, Guid.NewGuid(), "refund.updated", "succeeded"))).ShouldBe(HttpStatusCode.OK);

        _log.Text.ShouldContain("Refund re_1 on the US account wasn't made here");
        _log.Text.ShouldContain($"order {order.Id} has no such refund");
        (await OrderAsync(order.Id)).PaymentStatus.ShouldBe(PaymentStatus.Paid);
    }

    [Fact]
    public async Task A_wrong_old_or_missing_signature_is_refused()
    {
        var order = await PlaceAsync();
        var success = Succeeded(order);

        (await SendAsync(success, secret: AuSecret)).ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(success, market: "au")).ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(success, signedAgo: TimeSpan.FromMinutes(6))).ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(success, signature: "")).ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(success.Replace("1678", "1679", StringComparison.Ordinal), signature: Sign(success, UsSecret, DateTimeOffset.UtcNow))).ShouldBe(HttpStatusCode.BadRequest);

        await NothingHappenedAsync(order.Id);
    }

    [Fact]
    public async Task Metadata_that_disagrees_with_our_own_row_is_refused()
    {
        var order = await PlaceAsync();

        (await SendAsync(Succeeded(order with { TenantId = Guid.NewGuid() }))).ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(Succeeded(order with { Id = Guid.NewGuid() }))).ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(Succeeded(order).Replace("tenant_id", "other", StringComparison.Ordinal))).ShouldBe(HttpStatusCode.BadRequest);

        _log.Text.ShouldContain($"its payment belongs to order {order.Id} of {_tenant}");
        await NothingHappenedAsync(order.Id);
    }

    [Fact]
    public async Task What_isnt_ours_or_isnt_needed_is_taken_and_left_alone()
    {
        var order = await PlaceAsync();

        (await SendAsync(Succeeded(order with { ProviderPaymentId = "pi_elsewhere" }))).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(About(order, "payment_intent.created"))).ShouldBe(HttpStatusCode.OK);
        (await SendAsync("""{"id":"evt_c","object":"event","api_version":"2026-11-18.endive","created":1,"livemode":false,"type":"customer.created","data":{"object":{"id":"cus_1","object":"customer"}}}"""))
            .ShouldBe(HttpStatusCode.OK);

        await NothingHappenedAsync(order.Id);
    }

    [Fact]
    public async Task An_event_we_cant_read_is_sent_again_later()
    {
        var order = await PlaceAsync();
        await using var unset = Api("");
        using var stripe = unset.CreateClient(new() { BaseAddress = new("https://demo.localhost") });

        (await SendAsync(Succeeded(order), to: stripe)).ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await SendAsync(Succeeded(order).Replace("\"livemode\":false", "\"livemode\":true", StringComparison.Ordinal))).ShouldBe(HttpStatusCode.ServiceUnavailable);

        await NothingHappenedAsync(order.Id);
    }

    [Fact]
    public async Task A_success_made_for_another_version_still_counts()
    {
        var order = await PlaceAsync();

        (await SendAsync(Succeeded(order).Replace("2026-11-18.endive", "2026-01-28.clover", StringComparison.Ordinal))).ShouldBe(HttpStatusCode.OK);

        (await OrderAsync(order.Id)).Status.ShouldBe(OrderStatus.Paid);
        _log.Text.ShouldContain("make a new webhook on that version");
    }

    [Fact]
    public async Task An_order_gets_a_new_version_when_only_its_payment_changes()
    {
        var order = await PlaceAsync();
        var before = (await OrderAsync(order.Id)).RowVersion;

        (await SendAsync(About(order, "payment_intent.processing"))).ShouldBe(HttpStatusCode.OK);
        var processing = (await OrderAsync(order.Id)).RowVersion;
        (await SendAsync(About(order, "payment_intent.processing"))).ShouldBe(HttpStatusCode.OK);

        processing.ShouldNotBe(before);
        (await OrderAsync(order.Id)).RowVersion.ShouldBe(processing, "nothing changed the second time");
    }

    [Fact]
    public async Task An_order_changed_while_its_success_is_handled_is_read_again()
    {
        var order = await PlaceAsync();
        _inbox.BeforeSave = () => InTenantAsync(async db =>
        {
            (await db.Orders.AsTracking().SingleAsync(Ct)).Instructions = "Changed meanwhile";
            return await db.SaveChangesAsync(Ct);
        });

        (await SendAsync(Succeeded(order))).ShouldBe(HttpStatusCode.OK);

        var paid = await OrderAsync(order.Id);
        (paid.Status, paid.Instructions, _inbox.Saves).ShouldBe((OrderStatus.Paid, "Changed meanwhile", 2));
    }

    [Fact]
    public async Task The_same_event_handled_while_it_is_handled_counts_once()
    {
        var order = await PlaceAsync();
        var decline = About(order, "payment_intent.payment_failed", id: "evt_same");
        _inbox.BeforeSave = () => SendAsync(decline);

        (await SendAsync(decline)).ShouldBe(HttpStatusCode.OK);

        _inbox.Saves.ShouldBe(2);
        (await InTenantAsync(db => db.ProcessedWebhooks.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task The_address_is_on_the_bare_domain_for_known_providers_and_markets()
    {
        using var restaurant = _api.CreateClient(new() { BaseAddress = new($"https://{_host}") });

        (await SendAsync("{}", to: restaurant)).ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync("{}", market: "nz")).ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync("{}", market: "0")).ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync("{}", provider: "test")).ShouldBe(HttpStatusCode.NotFound);
    }

    private static string Sign(string body, string secret, DateTimeOffset at)
    {
        var time = at.ToUnixTimeSeconds();
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{time}.{body}"));
        return $"t={time},v1={Convert.ToHexStringLower(hash)}";
    }

    private static string Succeeded(Placed order, long received = Total, string currency = "usd", string? id = null) =>
        About(order, "payment_intent.succeeded", received, currency, id);

    private static string About(Placed order, string type, long received = 0, string currency = "usd", string? id = null) => Event(order, type, id, new
    {
        id = order.ProviderPaymentId,
        @object = "payment_intent",
        amount = Total,
        amount_received = received,
        currency,
        metadata = new { tenant_id = order.TenantId, order_id = order.Id },
    });

    private static string Refunded(Placed order, Guid? refundId, string type, string status) => Event(order, type, null, new
    {
        id = "re_1",
        @object = "refund",
        amount = Total,
        payment_intent = order.ProviderPaymentId,
        status,
        metadata = refundId is { } id
            ? new Dictionary<string, string> { ["tenant_id"] = $"{order.TenantId}", ["order_id"] = $"{order.Id}", ["refund_id"] = $"{id}" }
            : [],
    });

    private static string Charged(Placed order) => Event(order, "charge.succeeded", null, new
    {
        id = "ch_1",
        @object = "charge",
        payment_intent = order.ProviderPaymentId,
        payment_method_details = new { type = "card", card = new { brand = "visa", last4 = "4242" } },
        metadata = new { tenant_id = order.TenantId, order_id = order.Id },
    });

    private static string Event(Placed order, string type, string? id, object about) => JsonSerializer.Serialize(new
    {
        id = id ?? $"evt_{type}_{order.ProviderPaymentId}",
        @object = "event",
        api_version = "2026-11-18.endive",
        created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        livemode = false,
        type,
        data = new { @object = about },
    });

    private WebApplicationFactory<Program> Api(string usSecret) => sql.Api.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Payments:Provider", "Stripe");
        builder.UseSetting("Payments:Stripe:US:WebhookSecret", usSecret);
        builder.UseSetting("Payments:Stripe:AU:WebhookSecret", AuSecret);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IPaymentGateway>(new ScriptedGateway { Provider = PaymentProviders.Stripe });
            services.AddSingleton<ILoggerProvider>(_log);
            services.AddScoped<WebhookInbox>();
            services.AddScoped<IWebhookInbox>(provider => new InterruptedInbox(provider.GetRequiredService<WebhookInbox>(), _inbox));
        });
    });

    private async Task<HttpStatusCode> SendAsync(
        string body, string market = "us", string provider = "stripe", string secret = UsSecret, TimeSpan signedAgo = default, string? signature = null, HttpClient? to = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/{provider}/{market}")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Stripe-Signature", signature ?? Sign(body, secret, DateTimeOffset.UtcNow - signedAgo));
        using var response = await (to ?? _stripe).SendAsync(request, Ct);
        return response.StatusCode;
    }

    private async Task<Placed> PlaceAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/{OrderableStore.Slug}/orders")
        {
            Content = JsonContent.Create(new
            {
                cart = new { orderType = "pickup", lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = Array.Empty<Guid>() } } },
                total = new { amount = Total, currency = "USD" },
                contact = new { name = "Ana Reyes", email = "ana@example.test", phone = "(312) 555-0101" },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await _visitor.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var order = await InTenantAsync(db => db.Orders.Include(row => row.Payments).SingleAsync(Ct));
        return new(_tenant, order.Id, order.Payments[0].ProviderPaymentId!);
    }

    private Task<Order> OrderAsync(Guid id) =>
        InTenantAsync(db => db.Orders.Include(order => order.Payments).Include(order => order.Refunds).Include(order => order.History).AsSplitQuery().SingleAsync(order => order.Id == id, Ct));

    private async Task NothingHappenedAsync(Guid id)
    {
        var order = await OrderAsync(id);
        (order.Status, order.Payments[0].Status).ShouldBe((OrderStatus.AwaitingPayment, PaymentState.Pending));
        (await InTenantAsync(db => db.ProcessedWebhooks.CountAsync(Ct))).ShouldBe(0);
    }

    private async Task<List<string>> AuditActorsAsync()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand(
            "EXEC sp_set_session_context N'TenantId', @tenant; SELECT [Action], [ActorName] FROM [audit].[AuditLog] WHERE [TenantId] = @tenant", connection);
        command.Parameters.AddWithValue("@tenant", _tenant);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var entries = new List<string>();
        while (await reader.ReadAsync(Ct))
        {
            entries.Add($"{reader.GetString(0)} by {reader.GetString(1)}");
        }

        return entries;
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    /// <summary>Something to happen once, between reading an order and saving it.</summary>
    private sealed class Interruption
    {
        public Func<Task>? BeforeSave { get; set; }

        public int Saves { get; set; }
    }

    private sealed class InterruptedInbox(WebhookInbox inbox, Interruption interruption) : IWebhookInbox
    {
        public Task<bool> SeenAsync(string provider, string externalEventId, CancellationToken cancellationToken) =>
            inbox.SeenAsync(provider, externalEventId, cancellationToken);

        public void Record(string provider, string externalEventId, ReadOnlySpan<byte> payload)
        {
            interruption.Saves++;
            if (interruption.BeforeSave is { } work)
            {
                interruption.BeforeSave = null;
                Task.Run(work).GetAwaiter().GetResult();
            }

            inbox.Record(provider, externalEventId, payload);
        }
    }

    private sealed record Placed(Guid TenantId, Guid Id, string ProviderPaymentId);
}
