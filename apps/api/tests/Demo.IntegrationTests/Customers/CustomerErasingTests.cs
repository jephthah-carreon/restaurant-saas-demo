using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Customers;

/// <summary>Emptying a customer's details, on the customer and on every order (D9.5 (4)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class CustomerErasingTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Person = "Quillfeather";

    private static readonly DateOnly _day = new(2026, 12, 20);

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _host = $"e-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private SalesPlace _place = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _place = await SalesRows.AddPlaceAsync(sql, "erasing", TaxPresets.Austin, stores: 2);
        await TenantRows.AddHostAsync(sql, _place.TenantId, _host);
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Everything_personal_goes_from_the_customer_and_all_their_orders_and_the_figures_stay()
    {
        var id = await AddCustomerAsync(Person);
        var other = await AddCustomerAsync("Someone Else");
        await SellAsync(id, 0, OrderStatus.Delivered);
        await SellAsync(id, 1, OrderStatus.Cancelled);
        await SellAsync(other, 0, OrderStatus.Delivered);
        var before = await FiguresAsync();
        before.ShouldContain("\"orders\":2");
        (await PersonalAsync(id)).ShouldAllBe(row => row.Value != null);
        var others = await PersonalAsync(other);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        (await PersonalAsync(id)).ShouldAllBe(row => row.Value == null);
        var listed = await owner.GetFromJsonAsync<JsonElement>($"/api/backoffice/stores/{_place.Stores[0]}/orders", Ct);
        listed.GetProperty("orders").EnumerateArray().Select(order => order.GetProperty("detailsErased").GetBoolean()).ShouldBe([true, false], ignoreOrder: true);
        (await PersonalAsync(other)).ShouldBe(others);
        (await FiguresAsync()).ShouldBe(before);
        await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            var customer = await db.Customers.SingleAsync(row => row.Id == id, Ct);
            var orders = await db.Orders.Include(order => order.Discounts).Where(order => order.CustomerId == id).ToListAsync(Ct);
            customer.ErasedAtUtc.ShouldNotBeNull();
            customer.MarketingConsent.ShouldBeFalse();
            orders.Count.ShouldBe(2);
            orders.ShouldAllBe(order => order.DetailsErasedAtUtc == customer.ErasedAtUtc);
            orders.SelectMany(order => order.Discounts).ShouldAllBe(discount => discount.Reason == null || !discount.Reason.Contains(Person));
            // The two of the other customer, and the one that is about no order.
            (await db.OutgoingEmails.CountAsync(Ct)).ShouldBe(2);
            return true;
        });
    }

    [Fact]
    public async Task The_audit_log_says_who_erased_whom_and_how_many_orders_and_nothing_personal()
    {
        var id = await AddCustomerAsync(Person);
        await SellAsync(id, 0, OrderStatus.Delivered);
        await SellAsync(id, 1, OrderStatus.Expired);
        using var owner = await OwnerAsync();

        using var first = await owner.PostAsync(Erase(id), null, Ct);
        using var again = await owner.PostAsync(Erase(id), null, Ct);

        (first.StatusCode, again.StatusCode).ShouldBe((HttpStatusCode.NoContent, HttpStatusCode.NoContent));
        var entries = await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
            await db.AuditLog.Where(row => row.Action == "customer.erased").ToListAsync(Ct));
        var entry = entries.ShouldHaveSingleItem();
        entry.EntityKey.ShouldBe(id.ToString("D"));
        entry.ActorId.ShouldNotBeNull();
        entry.Changes.ShouldNotBeNull().ShouldContain("\"orders\":2", Case.Insensitive);
        entry.Changes.ShouldNotContain(Person);
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.OutForDelivery)]
    public async Task An_order_that_isnt_finished_keeps_the_details_of_all(OrderStatus status)
    {
        var id = await AddCustomerAsync(Person);
        await SellAsync(id, 0, OrderStatus.Delivered);
        await SellAsync(id, 1, status);
        var before = await PersonalAsync(id);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Conflict, "customer.order_under_way");
        (await PersonalAsync(id)).ShouldBe(before);
        (await SalesRows.InTenantAsync(sql, _place.TenantId, db => db.AuditLog.AnyAsync(row => row.Action == "customer.erased", Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task It_needs_a_sign_in_of_the_last_five_minutes()
    {
        var id = await AddCustomerAsync(Person);
        var (email, owner) = await AddOwnerAsync();
        using var browser = owner;
        _time.Advance(TimeSpan.FromMinutes(6));

        using var late = await browser.PostAsync(Erase(id), null, Ct);
        await SignInRows.SignedInAsync(browser, email, _password);
        using var fresh = await browser.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(late, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
        fresh.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Only_who_may_erase_customers_in_every_store_can()
    {
        var id = await AddCustomerAsync(Person);
        using var manager = await MemberAsync(SystemRoles.Manager.Permissions, null);
        using var oneStore = await MemberAsync([Permissions.Customers.Read, Permissions.Customers.Erase], _place.Stores[0]);
        using var visitor = SignInRows.Browser(_api, _host);

        using var asManager = await manager.PostAsync(Erase(id), null, Ct);
        using var inOneStore = await oneStore.PostAsync(Erase(id), null, Ct);
        using var asVisitor = await visitor.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(asManager, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ProblemResponse.ShouldBeAsync(inOneStore, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
        asVisitor.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await PersonalAsync(id)).ShouldAllBe(row => row.Value != null);
    }

    [Fact]
    public async Task Another_restaurants_customer_is_not_found()
    {
        var other = await SalesRows.AddPlaceAsync(sql, "erasing-too", TaxPresets.Austin);
        var theirs = await AddCustomerAsync(Person, other);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(theirs), null, Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await SalesRows.InTenantAsync(sql, other.TenantId, db => db.Customers.Select(row => row.Name).SingleAsync(Ct))).ShouldBe(Person);
    }

    [Fact]
    public async Task Customers_of_a_shared_demo_restaurant_stay()
    {
        var id = await AddCustomerAsync(Person);
        await TenantRows.MarkSeededAsync(sql, _place.TenantId);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        (await PersonalAsync(id)).ShouldAllBe(row => row.Value != null);
    }

    private static string Erase(Guid id) => $"/api/backoffice/customers/{id}/erase";

    private Task<Guid> AddCustomerAsync(string name, SalesPlace? place = null) => SalesRows.InTenantAsync(sql, (place ?? _place).TenantId, async db =>
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var customer = db.Customers.Add(new()
        {
            Name = name,
            Email = email,
            EmailHash = Customer.HashOf(email),
            Phone = "555 0188",
            MarketingConsent = true,
            FirstOrderAtUtc = _day.ToDateTime(new(12, 0), DateTimeKind.Utc),
            LastOrderAtUtc = _day.ToDateTime(new(12, 0), DateTimeKind.Utc),
            OrderCount = 2,
        }).Entity;
        await db.SaveChangesAsync(Ct);
        return customer.Id;
    });

    /// <summary>An order with something in every personal column, on it and on what belongs to it, and an email about it.</summary>
    private async Task SellAsync(Guid customerId, int store, OrderStatus status)
    {
        var comp = new OrderDiscount { Kind = OrderDiscountKind.Comp, Reason = $"{Person} waited", AmountMinor = 100, CreatedAtUtc = _time.GetUtcNow().UtcDateTime };
        var sale = new Sale(_day, 12, [new(0, 1, 1000)])
        {
            Store = store,
            Type = OrderType.Delivery,
            Discount = 100,
            Discounts = [comp],
            IsPaid = status is not (OrderStatus.AwaitingPayment or OrderStatus.Expired),
        };
        var orderId = await SalesRows.SellAsync(sql, _place, sale, order =>
        {
            var utc = order.PlacedAtUtc;
            order.CustomerId = customerId;
            Fill(order);
            if (status is OrderStatus.Expired)
            {
                order.ExpireUnpaid(utc);
                return;
            }

            if (status is OrderStatus.Cancelled)
            {
                order.CancelPaid(utc, ActorType.StaffMember, null);
            }

            foreach (var step in new[] { OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Delivered })
            {
                if (status == step || (status is OrderStatus.OutForDelivery or OrderStatus.Delivered && order.Status != status))
                {
                    order.MoveTo(step, utc, ActorType.StaffMember, null);
                }
            }

            order.DeliveryJobs.ForEach(Fill);
            if (status is OrderStatus.Delivered or OrderStatus.Cancelled)
            {
                var refund = new Refund { PaymentId = order.Payments[0].Id, AmountMinor = 100, Reason = RefundReason.Quality, BusinessDate = _day, LocalHour = 13 };
                Fill(refund);
                order.GiveBack(refund);
            }
        });
        await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            foreach (var about in new Guid?[] { orderId, null })
            {
                if (about is null && await db.OutgoingEmails.AnyAsync(email => email.OrderId == null, Ct))
                {
                    continue;
                }

                db.OutgoingEmails.Add(new() { Id = Guid.NewGuid(), OrderId = about, To = "someone@example.test", Subject = "Order 1 is confirmed", TextBody = Person });
            }

            return await db.SaveChangesAsync(Ct);
        });
    }

    /// <summary>Puts something in each column marked as personal, so one added later is tested too.</summary>
    private static void Fill(object row)
    {
        foreach (var property in row.GetType().GetProperties().Where(property => property.IsDefined(typeof(PersonalDataAttribute), inherit: false)))
        {
            object value = Nullable.GetUnderlyingType(property.PropertyType) == typeof(decimal) ? 12.5m
                : property.PropertyType == typeof(byte[]) ? System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)
                : property.Name is nameof(Order.AddressPostalCode) or nameof(Order.AddressRegion) ? "TX" : Person;
            property.SetValue(row, value);
        }
    }

    /// <summary>What each personal column of the customer and of what they ordered has in it.</summary>
    private Task<List<(string Column, string? Value)>> PersonalAsync(Guid customerId) => SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
    {
        var customer = await db.Customers.SingleAsync(row => row.Id == customerId, Ct);
        var orders = await db.Orders.AsSplitQuery().Include(order => order.DeliveryJobs).Include(order => order.Refunds)
            .Where(order => order.CustomerId == customerId).OrderBy(order => order.Id).ToListAsync(Ct);
        return new object[] { customer }.Concat(orders).Concat(orders.SelectMany(order => order.DeliveryJobs)).Concat(orders.SelectMany(order => order.Refunds))
            .SelectMany(row => row.GetType().GetProperties()
                .Where(property => property.IsDefined(typeof(PersonalDataAttribute), inherit: false))
                .Select(property => ($"{row.GetType().Name}.{property.Name}", property.GetValue(row) is byte[] bytes ? Convert.ToHexString(bytes) : property.GetValue(row)?.ToString())))
            .ToList();
    });

    /// <summary>The reports of the day, as staff see them.</summary>
    private async Task<string> FiguresAsync()
    {
        await SalesRows.RefreshAsync(sql, TimeProvider.System);
        // A host of its own, since an answer is kept for a while.
        await using var api = sql.Api.WithWebHostBuilder(_ => { });
        using var reader = await MemberAsync([Permissions.Reports.Read], null, api);
        var all = new List<string>();
        foreach (var report in new[] { "sales-by-day", "products", "taxes", "refunds" })
        {
            using var response = await reader.GetAsync($"/api/backoffice/reports/{report}?period=custom&from={_day:yyyy-MM-dd}&to={_day:yyyy-MM-dd}", Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, report);
            var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>(Ct);
            all.AddRange(body.ShouldNotBeNull().Where(part => part.Key != "changesUpTo").Select(part => $"{part.Key} {part.Value}"));
        }

        return string.Join('\n', all);
    }

    private async Task<HttpClient> OwnerAsync() => (await AddOwnerAsync()).Browser;

    private async Task<(string Email, HttpClient Browser)> AddOwnerAsync()
    {
        var email = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _place.TenantId, await SignInRows.AddAccountAsync(sql, email, _password));
        var browser = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return (email, browser);
    }

    private async Task<HttpClient> MemberAsync(IEnumerable<string> permissions, Guid? onlyStore, WebApplicationFactory<Program>? api = null)
    {
        var email = SignInRows.NewEmail("member");
        var member = await SignInRows.AddMemberWithRoleAsync(sql, _place.TenantId, await SignInRows.AddAccountAsync(sql, email, _password), null, [.. permissions]);
        if (onlyStore is { } storeId)
        {
            await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
            {
                (await db.Memberships.AsTracking().SingleAsync(row => row.Id == member, Ct)).AllStores = false;
                db.MembershipStores.Add(new() { MembershipId = member, StoreId = storeId });
                return await db.SaveChangesAsync(Ct);
            });
        }

        var browser = SignInRows.Browser(api ?? _api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }
}
