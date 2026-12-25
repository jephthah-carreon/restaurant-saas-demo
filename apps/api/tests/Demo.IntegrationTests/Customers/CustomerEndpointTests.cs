using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.IntegrationTests.Customers;

/// <summary>The restaurant's customers for its staff (D9.5 (1), (2)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class CustomerEndpointTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Search = "/api/backoffice/customers/search";

    private static readonly DateTime _noon = new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    private readonly string _host = $"c-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly LogLines _log = new();
    private WebApplicationFactory<Program> _api = null!;
    private SalesPlace _place = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _place = await SalesRows.AddPlaceAsync(sql, "customers", TaxPresets.Austin, stores: 2);
        await TenantRows.AddHostAsync(sql, _place.TenantId, _host);
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(_log)));
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_customers_come_by_their_last_order_a_page_at_a_time()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            // Two of them ordered at the same moment.
            ids.Add(await AddAsync($"Guest {i}", $"guest{i}@example.test", "555 0100", orders: i, last: _noon.AddHours(Math.Max(i, 1))));
        }

        using var owner = await MemberAsync(null, Permissions.Customers.Read);
        var first = await SearchAsync(owner, new { limit = 2 });
        var second = await SearchAsync(owner, new { limit = 2, cursor = Cursor(first) });
        var third = await SearchAsync(owner, new { limit = 2, cursor = Cursor(second) });

        IdsOf(first).ShouldBe([ids[4], ids[3]]);
        IdsOf(first).Concat(IdsOf(second)).Concat(IdsOf(third)).ShouldBe(ids, ignoreOrder: true);
        Cursor(third).ShouldBeNull();
        var newest = first.GetProperty("customers")[0];
        (newest.GetProperty("name").GetString(), newest.GetProperty("email").GetString(), newest.GetProperty("orderCount").GetInt32())
            .ShouldBe(("Guest 4", "guest4@example.test", 4));
        newest.GetProperty("lastOrderAt").GetDateTimeOffset().ShouldBe(new(_noon.AddHours(4)));
        var never = third.GetProperty("customers").EnumerateArray().Concat(second.GetProperty("customers").EnumerateArray()).Single(row => row.GetProperty("id").GetGuid() == ids[0]);
        (never.GetProperty("orderCount").GetInt32(), never.GetProperty("firstOrderAt").ValueKind, never.GetProperty("lastOrderAt").ValueKind)
            .ShouldBe((0, JsonValueKind.Null, JsonValueKind.Null));
    }

    [Theory]
    [InlineData("river", "Dana Rivers")]
    [InlineData("DANA@", "Dana Rivers")]
    [InlineData("(512) 555-0188", "Dana Rivers")]
    [InlineData("0188", "Dana Rivers")]
    [InlineData("100%", "Joe 100% Smith")]
    [InlineData("_", "Under_score")]
    [InlineData("nobody", null)]
    public async Task They_are_found_by_a_part_of_the_name_email_or_phone_number(string search, string? name)
    {
        await AddAsync("Dana Rivers", "dana@example.test", "+1 512-555-0188");
        await AddAsync("Joe 100% Smith", "joe@example.test", "+1 512-555-0999");
        await AddAsync("Under_score", "under@example.test", "+61 2 5550 1234");
        using var owner = await MemberAsync(null, Permissions.Customers.Read);

        var found = await SearchAsync(owner, new { search });

        found.GetProperty("customers").EnumerateArray().Select(row => row.GetProperty("name").GetString()).ShouldBe(name is null ? [] : [name]);
    }

    [Fact]
    public async Task One_customer_has_their_orders_in_the_stores_the_member_can_see()
    {
        var id = await AddAsync("Dana Rivers", "dana@example.test", "555 0188", orders: 3);
        var day = new DateOnly(2026, 12, 20);
        var orders = new List<Guid>();
        foreach (var (store, hour) in new[] { (0, 10), (1, 12), (0, 14) })
        {
            orders.Add(await SalesRows.SellAsync(sql, _place, new(day, hour, [new(0, 1, 1000)]) { Store = store }, order => order.CustomerId = id));
        }

        await SalesRows.SellAsync(sql, _place, new(day, 15, [new(0, 1, 1000)]));
        using var owner = await MemberAsync(null, Permissions.Customers.Read);
        using var one = await MemberAsync(_place.Stores[0], Permissions.Customers.Read);

        var customer = await GetAsync(owner, $"/api/backoffice/customers/{id}");
        var all = await GetAsync(owner, $"/api/backoffice/customers/{id}/orders?limit=2");
        var rest = await GetAsync(owner, $"/api/backoffice/customers/{id}/orders?limit=2&cursor={Cursor(all)}");
        var theirs = await GetAsync(one, $"/api/backoffice/customers/{id}/orders");

        (customer.GetProperty("name").GetString(), customer.GetProperty("phone").GetString(), customer.GetProperty("orderCount").GetInt32()).ShouldBe(("Dana Rivers", "555 0188", 3));
        OrdersOf(all).ShouldBe([orders[2], orders[1]]);
        OrdersOf(rest).ShouldBe([orders[0]]);
        Cursor(rest).ShouldBeNull();
        OrdersOf(theirs).ShouldBe([orders[2], orders[0]]);
        var row = all.GetProperty("orders")[1];
        (row.GetProperty("storeId").GetGuid(), row.GetProperty("total").GetProperty("amount").GetInt64()).ShouldBe((_place.Stores[1], 1083));
        row.GetProperty("storeName").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task An_erased_customer_has_no_details_left_and_is_found_by_none()
    {
        var id = await AddAsync(null, null, null, erased: true);
        using var owner = await MemberAsync(null, Permissions.Customers.Read);

        var row = (await SearchAsync(owner, new { })).GetProperty("customers").EnumerateArray().ShouldHaveSingleItem();

        (row.GetProperty("id").GetGuid(), row.GetProperty("name").ValueKind, row.GetProperty("isErased").GetBoolean()).ShouldBe((id, JsonValueKind.Null, true));
        IdsOf(await SearchAsync(owner, new { search = "erased" })).ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_restaurants_customer_is_not_found()
    {
        var other = await SalesRows.AddPlaceAsync(sql, "other", TaxPresets.Austin);
        var theirs = await AddAsync("Dana Rivers", "dana@example.test", "555 0188", tenantId: other.TenantId);
        using var owner = await MemberAsync(null, Permissions.Customers.Read);

        foreach (var path in new[] { $"/api/backoffice/customers/{theirs}", $"/api/backoffice/customers/{theirs}/orders", $"/api/backoffice/customers/{Guid.NewGuid()}/orders" })
        {
            using var response = await owner.GetAsync(path, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }

        IdsOf(await SearchAsync(owner, new { search = "Dana" })).ShouldBeEmpty();
    }

    [Fact]
    public async Task Customers_need_a_session_and_their_permission()
    {
        var id = await AddAsync("Dana Rivers", "dana@example.test", "555 0188");
        using var visitor = SignInRows.Browser(_api, _host);
        using var cook = await MemberAsync(null, Permissions.Orders.Read);

        foreach (var (browser, status) in new[] { (visitor, HttpStatusCode.Unauthorized), (cook, HttpStatusCode.Forbidden) })
        {
            using var search = await browser.PostAsJsonAsync(Search, new { }, Ct);
            using var one = await browser.GetAsync($"/api/backoffice/customers/{id}", Ct);
            using var orders = await browser.GetAsync($"/api/backoffice/customers/{id}/orders", Ct);

            new[] { search.StatusCode, one.StatusCode, orders.StatusCode }.ShouldAllBe(code => code == status);
        }
    }

    [Theory]
    [InlineData("""{"limit":0}""", "limit")]
    [InlineData("""{"limit":201}""", "limit")]
    [InlineData("""{"cursor":"nonsense"}""", "cursor")]
    public async Task A_search_without_an_answer_names_the_field(string body, string field)
    {
        using var owner = await MemberAsync(null, Permissions.Customers.Read);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await owner.PostAsync(Search, content, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").EnumerateObject().ShouldHaveSingleItem().Name.ShouldBe(field);
    }

    [Fact]
    public async Task What_was_searched_for_is_in_no_log_and_no_audit_entry()
    {
        const string Name = "Quillfeather";
        await AddAsync($"Dana {Name}", "dana.quill@example.test", "555 0188");
        using var owner = await MemberAsync(null, Permissions.Customers.Read);

        var found = await SearchAsync(owner, new { search = Name, limit = 1 });
        await GetAsync(owner, $"/api/backoffice/customers/{IdsOf(found).Single()}");

        _log.Lines.ShouldNotBeEmpty();
        _log.Text.ShouldNotContain(Name, Case.Insensitive);
        _log.Text.ShouldNotContain("dana.quill", Case.Insensitive);
        var audited = await SalesRows.InTenantAsync(sql, _place.TenantId, async db => await db.AuditLog.Select(entry => entry.Changes).ToListAsync(Ct));
        string.Join('\n', audited).ShouldNotContain(Name, Case.Insensitive);
    }

    private Task<Guid> AddAsync(string? name, string? email, string? phone, int orders = 1, DateTime? last = null, bool erased = false, Guid? tenantId = null) =>
        SalesRows.InTenantAsync(sql, tenantId ?? _place.TenantId, async db =>
        {
            var customer = db.Customers.Add(new()
            {
                Name = name,
                Email = email,
                EmailHash = email is null ? null : Customer.HashOf(email),
                Phone = phone,
                FirstOrderAtUtc = _noon,
                LastOrderAtUtc = last ?? _noon,
                OrderCount = orders,
                ErasedAtUtc = erased ? _noon : null,
            }).Entity;
            await db.SaveChangesAsync(Ct);
            return customer.Id;
        });

    private static List<Guid> IdsOf(JsonElement page) => [.. page.GetProperty("customers").EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];

    private static List<Guid> OrdersOf(JsonElement page) => [.. page.GetProperty("orders").EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];

    private static string? Cursor(JsonElement page) => page.GetProperty("nextCursor").GetString();

    private static async Task<JsonElement> SearchAsync(HttpClient browser, object request)
    {
        using var response = await browser.PostAsJsonAsync(Search, request, Ct);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> GetAsync(HttpClient browser, string path)
    {
        using var response = await browser.GetAsync(path, Ct);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<HttpClient> MemberAsync(Guid? onlyStore, string permission)
    {
        var email = SignInRows.NewEmail("member");
        var member = await SignInRows.AddMemberWithRoleAsync(sql, _place.TenantId, await SignInRows.AddAccountAsync(sql, email, _password), null, [permission]);
        if (onlyStore is { } storeId)
        {
            await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
            {
                (await db.Memberships.AsTracking().SingleAsync(row => row.Id == member, Ct)).AllStores = false;
                db.MembershipStores.Add(new() { MembershipId = member, StoreId = storeId });
                return await db.SaveChangesAsync(Ct);
            });
        }

        var browser = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }
}
