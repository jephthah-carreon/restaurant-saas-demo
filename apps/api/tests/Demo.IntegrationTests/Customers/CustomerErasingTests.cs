using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Customers;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Customers;

/// <summary>Emptying a customer's details, on the customer and on every order (D9.5 (4)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class CustomerErasingTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateOnly _day = new(2026, 12, 20);

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _host = $"e-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly DeadlockOnce _deadlock = new();
    private WebApplicationFactory<Program> _api = null!;
    private SalesPlace _place = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _place = await SalesRows.AddPlaceAsync(sql, "erasing", TaxPresets.Austin, stores: 2);
        await TenantRows.AddHostAsync(sql, _place.TenantId, _host);
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .AddSingleton<TimeProvider>(_time)
            .ConfigureDbContext<DemoDbContext>(options => options.AddInterceptors(_deadlock))));
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Everything_personal_goes_from_the_customer_and_all_their_orders_and_the_figures_stay()
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        var other = await CustomerRows.AddCustomerAsync(sql, _place, _day, "Someone Else");
        await CustomerRows.SellAsync(sql, _place, _day, id, 0, OrderStatus.Delivered);
        await CustomerRows.SellAsync(sql, _place, _day, id, 1, OrderStatus.Cancelled);
        await CustomerRows.SellAsync(sql, _place, _day, other, 0, OrderStatus.Delivered);
        var before = await FiguresAsync();
        before.ShouldContain("\"orders\":2");
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldAllBe(row => row.Value != null);
        var others = await CustomerRows.PersonalAsync(sql, _place, other);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldAllBe(row => row.Value == null);
        var listed = await owner.GetFromJsonAsync<JsonElement>($"/api/backoffice/stores/{_place.Stores[0]}/orders", Ct);
        listed.GetProperty("orders").EnumerateArray().Select(order => order.GetProperty("detailsErased").GetBoolean()).ShouldBe([true, false], ignoreOrder: true);
        (await CustomerRows.PersonalAsync(sql, _place, other)).ShouldBe(others);
        (await FiguresAsync()).ShouldBe(before);
        await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            var customer = await db.Customers.SingleAsync(row => row.Id == id, Ct);
            var orders = await db.Orders.Include(order => order.Discounts).Where(order => order.CustomerId == id).ToListAsync(Ct);
            customer.ErasedAtUtc.ShouldNotBeNull();
            customer.MarketingConsent.ShouldBeFalse();
            orders.Count.ShouldBe(2);
            orders.ShouldAllBe(order => order.DetailsErasedAtUtc == customer.ErasedAtUtc);
            orders.SelectMany(order => order.Discounts).ShouldAllBe(discount => discount.Reason == null || !discount.Reason.Contains(CustomerRows.Person));
            // The two of the other customer, and the one that is about no order.
            (await db.OutgoingEmails.CountAsync(Ct)).ShouldBe(2);
            return true;
        });
    }

    [Fact]
    public async Task An_order_being_placed_is_waited_for_and_keeps_its_customer()
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        await CustomerRows.SellAsync(sql, _place, _day, id, 0, OrderStatus.Delivered);
        using var owner = await OwnerAsync();

        var (erasing, waited) = await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            await using var checkout = await db.Database.BeginTransactionAsync(Ct);
            await db.LockUntilCommitAsync(CustomerErasing.LockName(id), Ct);
            var erasing = owner.PostAsync(Erase(id), null, Ct);
            var waited = await Task.WhenAny(erasing, Task.Delay(TimeSpan.FromSeconds(2), Ct)) != erasing;
            await CustomerRows.SellAsync(sql, _place, _day, id, 1, OrderStatus.AwaitingPayment);
            await checkout.CommitAsync(Ct);
            return (await erasing, waited);
        });

        using var response = erasing;
        waited.ShouldBeTrue();
        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Conflict, "customer.order_under_way");
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldAllBe(row => row.Value != null);
    }

    [Fact]
    public async Task Losing_a_deadlock_starts_the_erasing_over()
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        await CustomerRows.SellAsync(sql, _place, _day, id, 0, OrderStatus.Delivered);
        using var owner = await OwnerAsync();
        _deadlock.Next = true;

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
        _deadlock.Next.ShouldBeFalse();
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldAllBe(row => row.Value == null);
    }

    [Fact]
    public async Task The_audit_log_says_who_erased_whom_and_how_many_orders_and_nothing_personal()
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        await CustomerRows.SellAsync(sql, _place, _day, id, 0, OrderStatus.Delivered);
        await CustomerRows.SellAsync(sql, _place, _day, id, 1, OrderStatus.Expired);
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
        entry.Changes.ShouldNotContain(CustomerRows.Person);
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.OutForDelivery)]
    public async Task An_order_that_isnt_finished_keeps_the_details_of_all(OrderStatus status)
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        await CustomerRows.SellAsync(sql, _place, _day, id, 0, OrderStatus.Delivered);
        await CustomerRows.SellAsync(sql, _place, _day, id, 1, status);
        var before = await CustomerRows.PersonalAsync(sql, _place, id);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Conflict, "customer.order_under_way");
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldBe(before);
        (await SalesRows.InTenantAsync(sql, _place.TenantId, db => db.AuditLog.AnyAsync(row => row.Action == "customer.erased", Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task It_needs_a_sign_in_of_the_last_five_minutes()
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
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
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        using var manager = await MemberAsync(SystemRoles.Manager.Permissions, null);
        using var oneStore = await MemberAsync([Permissions.Customers.Read, Permissions.Customers.Erase], _place.Stores[0]);
        using var visitor = SignInRows.Browser(_api, _host);

        using var asManager = await manager.PostAsync(Erase(id), null, Ct);
        using var inOneStore = await oneStore.PostAsync(Erase(id), null, Ct);
        using var asVisitor = await visitor.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(asManager, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ProblemResponse.ShouldBeAsync(inOneStore, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
        asVisitor.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldAllBe(row => row.Value != null);
    }

    [Fact]
    public async Task Another_restaurants_customer_is_not_found()
    {
        var other = await SalesRows.AddPlaceAsync(sql, "erasing-too", TaxPresets.Austin);
        var theirs = await CustomerRows.AddCustomerAsync(sql, other, _day);
        using var owner = await OwnerAsync();

        using var response = await owner.PostAsync(Erase(theirs), null, Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await SalesRows.InTenantAsync(sql, other.TenantId, db => db.Customers.Select(row => row.Name).SingleAsync(Ct))).ShouldBe(CustomerRows.Person);
    }

    [Fact]
    public async Task Customers_of_a_shared_demo_restaurant_stay()
    {
        var id = await CustomerRows.AddCustomerAsync(sql, _place, _day);
        using var owner = await OwnerAsync();
        (await RefusalAsync()).ShouldBeNull();
        await TenantRows.MarkSeededAsync(sql, _place.TenantId);

        using var response = await owner.PostAsync(Erase(id), null, Ct);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        (await CustomerRows.PersonalAsync(sql, _place, id)).ShouldAllBe(row => row.Value != null);
        (await RefusalAsync()).ShouldNotBeNull().ShouldContain("visitors share");

        async Task<string?> RefusalAsync() =>
            (await owner.GetFromJsonAsync<JsonElement>($"/api/backoffice/customers/{id}", Ct)).GetProperty("eraseRefusal").GetString();
    }

    private static string Erase(Guid id) => $"/api/backoffice/customers/{id}/erase";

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

    /// <summary>Makes the next emptying of orders the one a deadlock ends.</summary>
    private sealed class DeadlockOnce : DbCommandInterceptor
    {
        public bool Next { get; set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Next && command.CommandText.Contains("DECLARE @orders", StringComparison.Ordinal))
            {
                Next = false;
                throw new DeadlockVictimException("Chosen as the deadlock's victim.");
            }

            return new(result);
        }
    }
}
