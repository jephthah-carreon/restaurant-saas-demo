using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Features.Storefront;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Checkout;

/// <summary>Ordering from the QR code on a table (D1.12a, D10.3 (8)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TableOrderTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"q-{Guid.NewGuid():N}.demo.localhost";
    private Guid _tenant;
    private Guid _burger;
    private Guid _table;
    private string _token = null!;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "table-orders");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        await ChangeAsync(async db => (await db.StoreOrderingSettings.AsTracking().SingleAsync(Ct)).WebTable = true);
        (_table, _token) = await AddTableAsync("austin", "Patio 1");
        _visitor = SignInRows.Browser(sql.Api, _host);
    }

    public ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_code_names_its_store_and_table()
    {
        using var response = await LookUpAsync(_visitor, _token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var table = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        (table.GetProperty("storeSlug").GetString(), table.GetProperty("name").GetString()).ShouldBe(("austin", "Patio 1"));
    }

    [Fact]
    public async Task An_order_from_a_code_is_for_that_table_and_keeps_its_name()
    {
        using var response = await PlaceAsync(_token);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        await ChangeTableAsync(table => table.Name = "Window");
        var order = await InTenantAsync(db => db.Orders.SingleAsync(Ct));
        (order.Source, order.Type, order.TableNumber).ShouldBe((OrderSource.Web, OrderType.DineIn, "Patio 1"));
        var placed = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        using var tracked = await _visitor.PostAsJsonAsync("/api/storefront/orders/tracking", new { token = placed.GetProperty("token").GetString() }, Ct);
        (await tracked.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("tableNumber").GetString().ShouldBe("Patio 1");
    }

    [Fact]
    public async Task A_replaced_code_is_refused_even_by_someone_already_ordering()
    {
        await ChangeTableAsync(table => table.ReplaceCode());

        await RefusedAsync(_visitor, _token);
    }

    [Fact]
    public async Task The_code_of_an_archived_table_is_refused()
    {
        await ChangeAsync(async db => db.StoreTables.Remove(await db.StoreTables.AsTracking().SingleAsync(Ct)));

        await RefusedAsync(_visitor, _token);
    }

    [Fact]
    public async Task A_changed_code_is_refused()
    {
        var last = _token[^2] == 'A' ? 'B' : 'A';
        foreach (var token in new[] { _token[..^2] + last + _token[^1], _token[..^1], "x" + _token, "nonsense" })
        {
            await RefusedAsync(_visitor, token);
        }
    }

    [Fact]
    public async Task A_code_works_only_at_its_own_store_and_restaurant()
    {
        await TenantRows.AddStoreAsync(sql, _tenant, "dallas");
        var (_, dallas) = await AddTableAsync("dallas", "1");
        var other = await TenantRows.AddPlacedTenantAsync(sql, "table-orders-other");
        await TenantRows.AddHostAsync(sql, other, "x" + _host);
        using var elsewhere = SignInRows.Browser(sql.Api, "x" + _host);

        using var atAustin = await PlaceAsync(dallas);
        using var lookedUp = await LookUpAsync(elsewhere, _token);

        await ProblemResponse.ShouldBeAsync(atAustin, HttpStatusCode.Conflict, "checkout.table_code_invalid");
        await ProblemResponse.ShouldBeAsync(lookedUp, HttpStatusCode.NotFound, "request.not_found");
    }

    [Fact]
    public async Task A_code_of_a_store_that_no_longer_sells_leads_nowhere()
    {
        await ChangeAsync(async db => (await db.Stores.AsTracking().SingleAsync(Ct)).Status = StoreStatus.Inactive);

        using var response = await LookUpAsync(_visitor, _token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, "request.not_found");
    }

    [Fact]
    public async Task Dine_in_needs_a_table_and_nothing_else_takes_one()
    {
        (await ErrorFieldsAsync(null)).ShouldBe(["Cart.OrderType"]);
        (await ErrorFieldsAsync(" ")).ShouldBe(["Cart.OrderType"]);
        (await ErrorFieldsAsync(_token, "pickup")).ShouldBe(["Table"]);
        (await ErrorFieldsAsync(new string('a', 101))).ShouldBe(["Table"]);
    }

    [Fact]
    public async Task A_store_that_stopped_taking_orders_at_tables_refuses_them()
    {
        await ChangeAsync(async db => (await db.StoreOrderingSettings.AsTracking().SingleAsync(Ct)).WebTable = false);

        using var response = await PlaceAsync(_token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Conflict, "checkout.not_orderable");
    }

    private async Task RefusedAsync(HttpClient browser, string token)
    {
        using var lookedUp = await LookUpAsync(browser, token);
        using var placed = await PlaceAsync(token);

        await ProblemResponse.ShouldBeAsync(lookedUp, HttpStatusCode.NotFound, "request.not_found");
        await ProblemResponse.ShouldBeAsync(placed, HttpStatusCode.Conflict, "checkout.table_code_invalid");
        (await InTenantAsync(db => db.Orders.CountAsync(Ct))).ShouldBe(0);
    }

    private static Task<HttpResponseMessage> LookUpAsync(HttpClient browser, string token) =>
        browser.PostAsJsonAsync("/api/storefront/tables/lookup", new { token }, Ct);

    private async Task<HttpResponseMessage> PlaceAsync(string? table, string type = "dineIn")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/storefront/austin/orders")
        {
            Content = JsonContent.Create(new
            {
                cart = new { orderType = type, lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = Array.Empty<Guid>() } } },
                total = new { amount = 1678, currency = "USD" },
                contact = new { name = "Ana Reyes", email = "ana@example.test", phone = "(312) 555-0101" },
                table,
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await _visitor.SendAsync(request, Ct);
    }

    private async Task<List<string>> ErrorFieldsAsync(string? table, string type = "dineIn")
    {
        using var response = await PlaceAsync(table, type);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private async Task<(Guid Id, string Token)> AddTableAsync(string store, string name)
    {
        var table = await InTenantAsync(async db =>
        {
            var added = db.StoreTables.Add(new StoreTable { StoreId = await db.Stores.Where(row => row.Slug == store).Select(row => row.Id).SingleAsync(Ct), Name = name }).Entity;
            await db.SaveChangesAsync(Ct);
            return added;
        });
        return (table.Id, sql.Api.Services.GetRequiredService<TableTokens>().For(table));
    }

    private Task<int> ChangeTableAsync(Action<StoreTable> change) =>
        ChangeAsync(async db => change(await db.StoreTables.AsTracking().SingleAsync(row => row.Id == _table, Ct)));

    private Task<int> ChangeAsync(Func<DemoDbContext, Task> change) => InTenantAsync(async db =>
    {
        await change(db);
        return await db.SaveChangesAsync(Ct);
    });

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
