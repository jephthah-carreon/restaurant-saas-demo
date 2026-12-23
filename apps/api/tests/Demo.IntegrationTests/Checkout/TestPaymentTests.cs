using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Checkout;

/// <summary>Paying with the test provider, which stands in for a real one's page and webhook.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TestPaymentTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"t-{Guid.NewGuid():N}.demo.localhost";
    private Guid _tenant;
    private Guid _burger;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "test-payments");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        _visitor = SignInRows.Browser(sql.Api, _host);
    }

    public ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_declined_card_can_be_tried_again_and_an_approved_one_pays_once()
    {
        var secret = await PlaceAsync();

        (await PayAsync(secret, approve: null)).ShouldBe("pending");
        (await PayAsync(secret, approve: false)).ShouldBe("pending");
        (await OrderAsync()).Status.ShouldBe(OrderStatus.AwaitingPayment);
        (await PayAsync(secret, approve: true)).ShouldBe("succeeded");
        (await PayAsync(secret, approve: null)).ShouldBe("succeeded");
        (await PayAsync(secret, approve: false)).ShouldBe("succeeded");
        (await PayAsync(secret, approve: true)).ShouldBe("succeeded");

        var order = await OrderAsync();
        (order.Status, order.PaymentStatus, order.Payments[0].CardLast4).ShouldBe((OrderStatus.Paid, PaymentStatus.Paid, "4242"));
        (await InTenantAsync(db => db.Customers.Select(customer => customer.OrderCount).SingleAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Orders_of_one_customer_that_are_paid_at_the_same_moment_are_all_paid()
    {
        var secrets = new List<string>();
        for (var order = 0; order < 4; order++)
        {
            secrets.Add(await PlaceAsync());
        }

        var states = await Task.WhenAll(secrets.Select(secret => PayAsync(secret, approve: true)));

        states.ShouldAllBe(state => state == "succeeded");
        (await InTenantAsync(db => db.Customers.SingleAsync(Ct))).OrderCount.ShouldBe(4);
    }

    [Fact]
    public async Task A_cancelled_order_cant_be_paid()
    {
        var secret = await PlaceAsync();
        await InTenantAsync(async db =>
        {
            (await db.Orders.AsTracking().Include(row => row.Payments).SingleAsync(Ct)).CancelUnpaid(DateTime.UtcNow, ActorType.System);
            return await db.SaveChangesAsync(Ct);
        });

        (await PayAsync(secret, approve: true)).ShouldBe("cancelled");

        (await OrderAsync()).Status.ShouldBe(OrderStatus.Cancelled);
    }

    [Fact]
    public async Task Only_the_restaurants_own_payments_are_found_and_only_with_the_whole_secret()
    {
        var secret = await PlaceAsync();
        var other = await TenantRows.AddPlacedTenantAsync(sql, "test-payments-other");
        await TenantRows.AddHostAsync(sql, other, "x" + _host);
        await TenantRows.ProvisionMenuAsync(sql, other);
        await InTenantAsync(OrderableStore.AddAsync, other);
        using var elsewhere = SignInRows.Browser(sql.Api, "x" + _host);

        using (var noStore = await SendAsync(_visitor, "nowhere", secret, approve: true))
        {
            await ProblemResponse.ShouldBeAsync(noStore, HttpStatusCode.NotFound, "request.not_found");
        }

        foreach (var (browser, sent) in new[] { (elsewhere, secret), (_visitor, secret[..^7]), (_visitor, "_secret") })
        {
            using var response = await SendAsync(browser, "austin", sent, approve: true);
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.BadRequest, "request.invalid");
        }

        (await OrderAsync()).Status.ShouldBe(OrderStatus.AwaitingPayment);
    }

    [Fact]
    public async Task The_payment_of_an_order_is_found_again_with_the_orders_token_only()
    {
        var placed = await PlaceOrderAsync();
        var token = placed.GetProperty("token").GetString()!;

        using var again = await FindAsync("austin", token);
        using var wrong = await FindAsync("austin", token[..^1]);
        using var empty = await FindAsync("austin", null);
        await TenantRows.AddStoreAsync(sql, _tenant, "boston");
        using var otherStore = await FindAsync("boston", token);

        again.StatusCode.ShouldBe(HttpStatusCode.OK, await again.Content.ReadAsStringAsync(Ct));
        again.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).ToString().ShouldBe(placed.GetProperty("payment").ToString());
        await ProblemResponse.ShouldBeAsync(wrong, HttpStatusCode.BadRequest, "request.invalid");
        await ProblemResponse.ShouldBeAsync(otherStore, HttpStatusCode.BadRequest, "request.invalid");
        await ProblemResponse.ShouldBeAsync(empty, HttpStatusCode.BadRequest, "request.invalid");

        Task<HttpResponseMessage> FindAsync(string store, string? sent) =>
            _visitor.PostAsJsonAsync($"/api/storefront/{store}/orders/payment", new { token = sent }, Ct);
    }

    [Fact]
    public async Task Theres_no_such_thing_where_a_real_provider_takes_the_payments()
    {
        var secret = await PlaceAsync();
        await using var api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Payments:Provider", "Stripe"));
        using var visitor = SignInRows.Browser(api, _host);

        using var response = await SendAsync(visitor, "austin", secret, approve: true);
        var options = await visitor.GetFromJsonAsync<JsonElement>("/api/storefront/austin/checkout", Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, "request.not_found");
        (await OrderAsync()).Status.ShouldBe(OrderStatus.AwaitingPayment);
        // Its keys aren't set here, so checkout says that it can't take payments instead of failing.
        options.GetProperty("payment").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient browser, string store, string clientSecret, bool? approve) =>
        browser.PostAsJsonAsync($"/api/storefront/{store}/test-payments", new { clientSecret, approve }, Ct);

    private async Task<string?> PayAsync(string clientSecret, bool? approve)
    {
        using var response = await SendAsync(_visitor, "austin", clientSecret, approve);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("state").GetString();
    }

    private async Task<string> PlaceAsync() =>
        (await PlaceOrderAsync()).GetProperty("payment").GetProperty("clientSecret").GetString()!;

    private async Task<JsonElement> PlaceOrderAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/storefront/austin/orders")
        {
            Content = JsonContent.Create(new
            {
                cart = new { orderType = "pickup", lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = Array.Empty<Guid>() } } },
                total = new { amount = 1678, currency = "USD" },
                contact = new { name = "Ana Reyes", email = "ana@example.test", phone = "(312) 555-0101" },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await _visitor.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private Task<Order> OrderAsync() => InTenantAsync(db => db.Orders.Include(order => order.Payments).SingleAsync(Ct));

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work, Guid? tenant = null)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant ?? _tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
