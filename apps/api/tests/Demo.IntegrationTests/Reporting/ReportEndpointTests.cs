using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Features.Ordering;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests.Reporting;

/// <summary>Who gets which reports, and what is refused (D6.4, D12.2).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class ReportEndpointTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Dashboard = "/api/backoffice/reports/dashboard";
    private const string TopProducts = "/api/backoffice/reports/top-products";
    private const string ByDay = "/api/backoffice/reports/sales-by-day";
    private const string Products = "/api/backoffice/reports/products";
    private const string Taxes = "/api/backoffice/reports/taxes";
    private const string Refunds = "/api/backoffice/reports/refunds";

    private static readonly string[] _all = [Dashboard, TopProducts, ByDay, Products, Taxes, Refunds];

    private readonly string _host = $"r-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private SalesPlace _place = null!;
    private DateOnly _today;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _place = await SalesRows.AddPlaceAsync(sql, "reports", TaxPresets.Austin, stores: 2, items: 3, combos: 1);
        await TenantRows.AddHostAsync(sql, _place.TenantId, _host);
        _today = await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
            (await db.Stores.SingleAsync(store => store.Id == _place.Stores[0], Ct)).TradingDayAt(DateTime.UtcNow).BusinessDate);
        // Its own host, so the cache starts empty.
        _api = sql.Api.WithWebHostBuilder(_ => { });
        await SellAsync(0, 1000);
        await SellAsync(1, 2000);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_member_sees_the_stores_they_work_in_and_no_others()
    {
        using var owner = await MemberAsync(null, Permissions.Reports.Read);
        using var one = await MemberAsync(_place.Stores[0], Permissions.Reports.Read);

        // Both ask for all of their stores, the one who sees more first.
        NetOf(await GetAsync(owner, Dashboard)).ShouldBe(3000);
        NetOf(await GetAsync(one, Dashboard)).ShouldBe(1000);
        NetOf(await GetAsync(owner, $"{Dashboard}?stores={_place.Stores[1]}")).ShouldBe(2000);
        (await GetAsync(one, TopProducts)).GetProperty("products")[0].GetProperty("netSales").GetProperty("amount").GetInt64().ShouldBe(1000);
        foreach (var path in _all)
        {
            await NotFoundAsync(one, $"{path}?stores={_place.Stores[1]}");
            await NotFoundAsync(one, $"{path}?stores={_place.Stores[0]},{_place.Stores[1]}");
            await NotFoundAsync(owner, $"{path}?stores={Guid.NewGuid()}");
        }
    }

    [Fact]
    public async Task Another_restaurants_store_is_not_found()
    {
        var other = await SalesRows.AddPlaceAsync(sql, "other", TaxPresets.Austin);
        using var owner = await MemberAsync(null, Permissions.Reports.Read);

        foreach (var path in _all)
        {
            await NotFoundAsync(owner, $"{path}?stores={other.Stores[0]}");
        }
    }

    [Fact]
    public async Task Reports_need_a_session_and_their_permission()
    {
        using var visitor = SignInRows.Browser(_api, _host);
        using var cook = await MemberAsync(null, Permissions.Orders.Read);

        foreach (var path in _all)
        {
            using var signedOut = await visitor.GetAsync(path, Ct);
            using var refused = await cook.GetAsync(path, Ct);

            signedOut.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Theory]
    [InlineData(Dashboard, "period=Today", "period")]
    [InlineData(Dashboard, "period=0", "period")]
    [InlineData(Dashboard, "period=custom&from=2026-01-01&to=2026-01-31&compare=true", "compare")]
    [InlineData(Dashboard, "period=custom&from=2026-01-01", "to")]
    [InlineData(Dashboard, "period=custom&to=2026-01-01", "from")]
    [InlineData(Dashboard, "period=custom&from=2026-01-02&to=2026-01-01", "to")]
    [InlineData(Dashboard, "period=custom&from=2025-01-01&to=2026-01-02", "to")]
    [InlineData(Dashboard, "period=custom&from=9999-12-30&to=9999-12-31", "to")]
    [InlineData(TopProducts, "period=custom&from=2026-01-01&to=2099-01-01", "to")]
    [InlineData(Dashboard, "period=today&from=2026-01-01", "from")]
    [InlineData(Dashboard, "stores=mine", "stores")]
    [InlineData(TopProducts, "by=tax", "by")]
    [InlineData(TopProducts, "combos=all", "combos")]
    [InlineData(Products, "combos=1", "combos")]
    [InlineData(ByDay, "period=custom&from=2026-01-01", "to")]
    [InlineData(Products, "period=0", "period")]
    [InlineData(Taxes, "stores=mine", "stores")]
    [InlineData(Refunds, "period=today&from=2026-01-01", "from")]
    [InlineData(TopProducts, "limit=0", "limit")]
    [InlineData(TopProducts, "limit=101", "limit")]
    public async Task A_question_without_an_answer_names_the_field(string path, string query, string field)
    {
        using var owner = await MemberAsync(null, Permissions.Reports.Read);

        using var response = await owner.GetAsync($"{path}?{query}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").EnumerateObject().ShouldHaveSingleItem().Name.ShouldBe(field);
    }

    [Theory]
    [InlineData(TopProducts)]
    [InlineData(Products)]
    public async Task Combos_are_counted_as_asked(string path)
    {
        // Item 3 is a combo, sold with Item 1 in it.
        await SalesRows.SellAsync(sql, _place, new(_today, 12, [new(2, 1, 0), new(0, 1, 500) { In = 0 }]));
        using var owner = await MemberAsync(null, Permissions.Reports.Read);

        var parts = await GetAsync(owner, $"{path}?period=today");
        var same = await GetAsync(owner, $"{path}?period=today&combos=parts");
        var whole = await GetAsync(owner, $"{path}?period=today&combos=whole");

        parts.GetRawText().ShouldNotContain("Item 3");
        same.GetRawText().ShouldBe(parts.GetRawText());
        whole.GetRawText().ShouldContain("Item 3");
    }

    [Fact]
    public async Task An_answer_is_kept_for_a_moment_and_says_what_it_counted()
    {
        using var owner = await MemberAsync(null, Permissions.Reports.Read);
        var first = await GetAsync(owner, $"{Dashboard}?period=today&compare=true");
        await SellAsync(0, 4000);

        var again = await GetAsync(owner, $"{Dashboard}?period=today&compare=true");
        var other = await GetAsync(owner, $"{Dashboard}?period=today");

        again.GetRawText().ShouldBe(first.GetRawText());
        NetOf(other).ShouldBe(7000);
        first.GetProperty("trendStep").GetString().ShouldBe("hour");
        first.GetProperty("changesUpTo").ValueKind.ShouldBe(JsonValueKind.String);
        var sales = first.GetProperty("currencies")[0];
        sales.GetProperty("currency").GetString().ShouldBe("USD");
        sales.GetProperty("figures").GetProperty("orders").GetInt32().ShouldBe(2);
        sales.GetProperty("figures").GetProperty("averageOrder").GetProperty("amount").GetInt64().ShouldBe(1500);
        sales.GetProperty("before").ValueKind.ShouldBe(JsonValueKind.Null, "the summaries aren't there yet");
        sales.GetProperty("byStore").EnumerateArray().Select(row => row.GetProperty("netSales").GetProperty("amount").GetInt64()).ShouldBe([1000, 2000]);
        sales.GetProperty("bySource")[0].GetProperty("source").GetString().ShouldBe("web");
        other.GetProperty("currencies")[0].TryGetProperty("before", out var before).ShouldBeTrue();
        before.ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Every_report_has_its_total_and_no_free_text()
    {
        const string Words = "Dana waited an hour";
        await SalesRows.SellAsync(
            sql,
            _place,
            new(_today, 12, [new(0, 1, 4000)]) { Discount = 1000, Discounts = [new() { Kind = OrderDiscountKind.Comp, Reason = Words, AmountMinor = 1000, CreatedAtUtc = DateTime.UtcNow }] },
            order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _today, 13, RefundReason.Late).Note = Words);
        using var owner = await MemberAsync(null, Permissions.Reports.Read);
        using var one = await MemberAsync(_place.Stores[1], Permissions.Reports.Read);

        var days = Only(await GetAsync(owner, ByDay));
        var products = Only(await GetAsync(owner, Products));
        var taxes = Only(await GetAsync(owner, Taxes));
        var refunds = await GetAsync(owner, Refunds);

        Cents(days.GetProperty("total"), "netSales").ShouldBe(3000);
        days.GetProperty("days")[0].GetProperty("figures").GetProperty("orders").GetInt32().ShouldBe(3);
        (Cents(products.GetProperty("total"), "grossSales"), Cents(products.GetProperty("total"), "netSales")).ShouldBe((7000, 3000));
        products.GetProperty("products")[0].GetProperty("name").GetString().ShouldBe("Item 1");
        // 8.25% of 60.00, of which the tax of 30.00 went back.
        (Cents(taxes, "collected"), Cents(taxes, "refunded"), Cents(taxes, "left")).ShouldBe((496, 248, 248));
        Cents(taxes.GetProperty("taxes")[0], "left").ShouldBe(248);
        var late = Only(refunds).GetProperty("refunds")[0];
        (late.GetProperty("reason").GetString(), Cents(late, "total")).ShouldBe(("late", 3248));
        Cents(Only(refunds), "refunded").ShouldBe(3248);
        (Only(refunds).GetProperty("discounts")[0].GetProperty("kind").GetString(), Cents(Only(refunds), "discounted")).ShouldBe(("comp", 1000));
        refunds.GetRawText().ShouldNotContain("Dana");
        Only(await GetAsync(one, Refunds)).GetProperty("refunds").GetArrayLength().ShouldBe(0);
        Cents(Only(await GetAsync(one, ByDay)).GetProperty("total"), "netSales").ShouldBe(2000);

        static JsonElement Only(JsonElement report) => report.GetProperty("currencies").EnumerateArray().ShouldHaveSingleItem();
        static long Cents(JsonElement row, string name) => row.GetProperty(name).GetProperty("amount").GetInt64();
    }

    private static long NetOf(JsonElement dashboard) =>
        dashboard.GetProperty("currencies")[0].GetProperty("figures").GetProperty("netSales").GetProperty("amount").GetInt64();

    private static async Task<JsonElement> GetAsync(HttpClient browser, string path)
    {
        using var response = await browser.GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task NotFoundAsync(HttpClient browser, string path)
    {
        using var response = await browser.GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
    }

    private Task<Guid> SellAsync(int store, long price) => SalesRows.SellAsync(sql, _place, new(_today, 12, [new(0, 1, price)]) { Store = store });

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
