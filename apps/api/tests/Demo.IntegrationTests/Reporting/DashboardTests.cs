using System.Globalization;
using Demo.Features.Ordering;
using Demo.Features.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Reporting;

/// <summary>What the dashboard counts for which period (D12.1 (5), D12.2).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DashboardTests(SqlServerFixture sql) : IAsyncLifetime
{
    /// <summary>A Friday; it is 15:30 in Chicago.</summary>
    private static readonly DateOnly _today = new(2026, 12, 25);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 21, 30, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Today_and_yesterday_come_from_the_orders_and_older_days_from_the_summaries_each_once()
    {
        var place = await PlaceAsync();
        for (var ago = 0; ago < 8; ago++)
        {
            await SellAsync(place, ago, 12, 100 * (1 << ago));
        }

        var early = await DashboardAsync(place, ReportPeriod.Last7Days);
        await RefreshAsync();
        var refreshedAt = _time.GetUtcNow().UtcDateTime;
        _time.Advance(TimeSpan.FromMinutes(10));
        await SellAsync(place, 0, 15, 5000);
        await SellAsync(place, 2, 15, 7000);
        var late = await DashboardAsync(place, ReportPeriod.Last7Days);

        (early.Currencies[0].Figures.NetMinor, early.ChangesUpToUtc).ShouldBe((300, null), "the summaries have nothing yet");
        // 1 + 2 + 4 + ... + 64, and the new order of today, but not yet the one of a day the summaries have.
        (late.Currencies[0].Figures.NetMinor, late.ChangesUpToUtc).ShouldBe((12700 + 5000, refreshedAt));
        (late.From, late.To).ShouldBe((_today.AddDays(-6), _today));
        var today = await DashboardAsync(place, ReportPeriod.Today);
        (today.Currencies[0].Figures.NetMinor, today.ChangesUpToUtc).ShouldBe((5100, _time.GetUtcNow().UtcDateTime));
        (await DashboardAsync(place, ReportPeriod.Yesterday)).Currencies[0].Figures.NetMinor.ShouldBe(200);
        (await DashboardAsync(place, ReportPeriod.Custom, new(_today.AddDays(-7), _today.AddDays(-2)))).Currencies[0].Figures.NetMinor
            .ShouldBe(400 + 800 + 1600 + 3200 + 6400 + 12800);
    }

    [Fact]
    public async Task Today_is_compared_with_the_same_weekday_up_to_this_hour()
    {
        var place = await PlaceAsync();
        await SellAsync(place, 7, 4, 100);
        await SellAsync(place, 7, 15, 200);
        await SellAsync(place, 7, 16, 400);
        // After midnight, still that trading day.
        await SellAsync(place, 7, 1, 800);
        await SellAsync(place, 6, 12, 1600);
        await RefreshAsync();

        var today = await DashboardAsync(place, ReportPeriod.Today, compare: true);
        var week = await DashboardAsync(place, ReportPeriod.Last7Days, compare: true);

        today.Currencies[0].Before.ShouldNotBeNull().NetMinor.ShouldBe(300);
        week.Currencies[0].Figures.NetMinor.ShouldBe(1600);
        week.Currencies[0].Before.ShouldNotBeNull().NetMinor.ShouldBe(300, "the last of those days counts up to this hour too");
        (await DashboardAsync(place, ReportPeriod.Today)).Currencies[0].Before.ShouldBeNull();
    }

    [Fact]
    public async Task The_trend_has_every_step_so_far_and_marks_the_unfinished_ones()
    {
        var place = await PlaceAsync();
        await SellAsync(place, 0, 4, 100);
        await SellAsync(place, 0, 15, 200);
        await SellAsync(place, 1, 1, 400);
        await SellAsync(place, 40, 12, 800);
        await RefreshAsync();

        var today = await DashboardAsync(place, ReportPeriod.Today);
        var yesterday = await DashboardAsync(place, ReportPeriod.Yesterday);
        var week = await DashboardAsync(place, ReportPeriod.Last7Days);
        var year = await DashboardAsync(place, ReportPeriod.Last12Months);
        var chosen = await DashboardAsync(place, ReportPeriod.Custom, new(new(2026, 9, 15), new(2026, 11, 30)));

        today.Step.ShouldBe(TrendStep.Hour);
        Trend(today).Select(point => point.Hour).ShouldBe(Enumerable.Range(4, 12).Select(hour => (int?)hour));
        Trend(today).Where(point => point.IsPartial).ShouldHaveSingleItem().Hour.ShouldBe(15);
        (Trend(today)[0].Figures.NetMinor, Trend(today)[^1].Figures.NetMinor).ShouldBe((100, 200));
        (Trend(yesterday).Count, Trend(yesterday).Exists(point => point.IsPartial)).ShouldBe((24, false));
        Trend(yesterday)[21].ShouldSatisfyAllConditions(point => point.Hour.ShouldBe(1), point => point.Figures.NetMinor.ShouldBe(400));
        (week.Step, Trend(week).Count).ShouldBe((TrendStep.Day, 7));
        Trend(week).Where(point => point.IsPartial).ShouldHaveSingleItem().Start.ShouldBe(_today);
        (year.Step, Trend(year).Count, Trend(year)[0].Start).ShouldBe((TrendStep.Month, 12, new(2026, 1, 1)));
        Trend(year).Where(point => point.IsPartial).ShouldHaveSingleItem().Start.ShouldBe(new(2026, 12, 1));
        (Trend(year)[10].Figures.NetMinor, Trend(year)[11].Figures.NetMinor).ShouldBe((800, 700));
        Trend(chosen).Select(point => (point.Start, point.IsPartial)).ShouldBe([(new(2026, 9, 15), true), (new(2026, 10, 1), false), (new(2026, 11, 1), false)]);
    }

    [Fact]
    public async Task Days_that_have_not_begun_are_not_in_the_trend()
    {
        var place = await PlaceAsync();
        await SellAsync(place, 0, 12, 100);

        var tomorrow = await DashboardAsync(place, ReportPeriod.Custom, new(_today.AddDays(1), _today.AddDays(1)));
        var both = await DashboardAsync(place, ReportPeriod.Custom, new(_today, _today.AddDays(1)));

        Trend(tomorrow).ShouldBeEmpty();
        Trend(both).ShouldHaveSingleItem().Start.ShouldBe(_today);
    }

    [Theory]
    // A later closeout: Friday started at 4 and lasts until 9 on Saturday.
    [InlineData(4, 9, "2026-12-25T11:30:00Z", 100, new[] { 4, 5 })]
    [InlineData(4, 9, "2026-12-26T12:30:00Z", 1500, null)]
    // An earlier one: Friday started at 9 and ended at 4 on Saturday.
    [InlineData(9, 4, "2026-12-25T16:30:00Z", 200, new[] { 9, 10 })]
    public async Task On_the_day_a_new_closeout_hour_starts_the_hours_count_from_when_the_day_began(int from, int to, string now, long before, int[]? hours)
    {
        var place = await PlaceAsync();
        await SetZoneAsync(place, 0, "America/Chicago", from);
        // Thursday, so it holds from Friday on.
        await SetZoneAsync(place, 0, "America/Chicago", to, new(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc));
        await SellAsync(place, 7, 5, 100);
        await SellAsync(place, 7, 10, 200);
        await SellAsync(place, 7, 23, 400);
        await SellAsync(place, 7, 2, 800);
        await RefreshAsync();
        _time.AdjustTime(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture));

        var today = await DashboardAsync(place, ReportPeriod.Today, compare: true);

        today.To.ShouldBe(_today);
        today.Currencies[0].Before.ShouldNotBeNull().NetMinor.ShouldBe(before);
        Trend(today).Select(point => point.Hour!.Value).ShouldBe(hours ?? Enumerable.Range(4, 24).Select(hour => hour % 24));
    }

    [Fact]
    public async Task The_day_after_a_new_closeout_hour_is_compared_with_a_day_of_the_old_one()
    {
        var place = await PlaceAsync();
        await SetZoneAsync(place, 0, "America/Chicago", 9, new(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc));
        await SellAsync(place, 6, 5, 100);
        await SellAsync(place, 6, 23, 200);
        await SellAsync(place, 6, 2, 400);
        await RefreshAsync();
        // Saturday, 23:30.
        _time.SetUtcNow(new(2026, 12, 27, 5, 30, 0, TimeSpan.Zero));

        (await DashboardAsync(place, ReportPeriod.Today, compare: true)).Currencies[0].Before.ShouldNotBeNull().NetMinor.ShouldBe(300);
    }

    [Fact]
    public async Task There_is_nothing_to_compare_with_until_the_summaries_have_those_days()
    {
        var place = await PlaceAsync();
        await SellAsync(place, 7, 12, 100);

        (await DashboardAsync(place, ReportPeriod.Today, compare: true)).Currencies[0].Before.ShouldBeNull();

        await RefreshAsync();
        (await DashboardAsync(place, ReportPeriod.Today, compare: true)).Currencies[0].Before.ShouldNotBeNull().NetMinor.ShouldBe(100);

        // The job hasn't run since.
        _time.Advance(TimeSpan.FromDays(8));
        (await DashboardAsync(place, ReportPeriod.Today, compare: true)).Currencies[0].Before.ShouldBeNull();
    }

    [Fact]
    public async Task A_step_that_only_some_stores_have_all_of_is_marked()
    {
        var place = await PlaceAsync(stores: 2);
        await SetZoneAsync(place, 1, "Pacific/Auckland");
        // It is New Year in Auckland and still December in Chicago.
        _time.SetUtcNow(new(2026, 12, 31, 21, 30, 0, TimeSpan.Zero));

        var year = await DashboardAsync(place, ReportPeriod.Last12Months);

        Trend(year).Where(point => point.IsPartial).Select(point => point.Start)
            .ShouldBe([new(2026, 1, 1), new(2026, 12, 1), new(2027, 1, 1)]);
    }

    [Fact]
    public async Task Sales_are_split_by_source_type_store_hour_and_tax()
    {
        var place = await PlaceAsync(stores: 3);
        await SalesRows.SellAsync(sql, place, Sale(0, 12, 1000));
        await SalesRows.SellAsync(sql, place, Sale(0, 13, 2000) with { Source = OrderSource.Kiosk, Type = OrderType.DineIn });
        await SalesRows.SellAsync(sql, place, Sale(2, 13, 4000) with { Store = 1 });
        await SalesRows.SellAsync(sql, place, Sale(1, 13, 8000) with { Store = 1 }, order =>
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _today, 14));
        await RefreshAsync();

        var sales = (await DashboardAsync(place, ReportPeriod.Last7Days)).Currencies.ShouldHaveSingleItem();

        sales.Sources.Select(row => (row.Key, row.Figures.NetMinor, row.Figures.Orders)).ShouldBe([(OrderSource.Web, 5000, 3), (OrderSource.Kiosk, 2000, 1)], ignoreOrder: true);
        sales.Types.Select(row => (row.Key, row.Figures.NetMinor)).ShouldBe([(OrderType.Pickup, 5000), (OrderType.DineIn, 2000)], ignoreOrder: true);
        sales.Stores.Select(row => row.Figures.NetMinor).ShouldBe([3000, 4000, 0]);
        sales.Hours.Select(row => (row.Key.Weekday, row.Key.Hour, row.Figures.NetMinor)).ShouldBe([
            (DayOfWeek.Wednesday, 13, 4000), (DayOfWeek.Thursday, 13, 8000), (DayOfWeek.Friday, 12, 1000), (DayOfWeek.Friday, 13, 2000), (DayOfWeek.Friday, 14, -8000),
        ]);
        sales.Taxes.Sum(tax => tax.TaxMinor - tax.TaxRefundMinor).ShouldBe(sales.Figures.TaxMinor);
        sales.Taxes.Sum(tax => tax.TaxRefundMinor).ShouldBeGreaterThan(0);
        (sales.Figures.RefundMinor, sales.Figures.Refunds).ShouldBe((8000, 1));
    }

    [Fact]
    public async Task Each_store_has_its_own_today()
    {
        var place = await PlaceAsync(stores: 2);
        await SetZoneAsync(place, 1, "Pacific/Auckland");
        // It is already 10:30 on Saturday there.
        await SalesRows.SellAsync(sql, place, Sale(-1, 9, 1000) with { Store = 1 });
        await SalesRows.SellAsync(sql, place, Sale(0, 9, 2000) with { Store = 1 });
        await SalesRows.SellAsync(sql, place, Sale(0, 9, 4000));

        var today = await DashboardAsync(place, ReportPeriod.Today);

        (today.From, today.To, today.Step).ShouldBe((_today, _today.AddDays(1), TrendStep.Hour));
        today.Currencies[0].Stores.Select(row => row.Figures.NetMinor).ShouldBe([4000, 1000]);
        Trend(today).Single(point => point.Hour == 9).Figures.NetMinor.ShouldBe(5000);
        Trend(today).Where(point => point.IsPartial).Select(point => point.Hour).ShouldBe([10, 11, 12, 13, 14, 15]);
    }

    [Fact]
    public async Task A_store_where_the_day_has_not_begun_adds_no_hours()
    {
        var place = await PlaceAsync(stores: 2);
        await SetZoneAsync(place, 1, "Pacific/Auckland");
        var tomorrow = _today.AddDays(1);

        var chosen = await DashboardAsync(place, ReportPeriod.Custom, new(tomorrow, tomorrow));

        Trend(chosen).Select(point => (point.Hour, point.IsPartial)).ShouldBe([(4, true), (5, true), (6, true), (7, true), (8, true), (9, true), (10, true)]);
    }

    [Fact]
    public async Task Two_currencies_are_never_added_up()
    {
        var place = await PlaceAsync();
        await SellAsync(place, 0, 12, 1000);
        await SalesRows.SellAsync(sql, place with { Taxes = TaxPresets.Sydney }, Sale(0, 12, 1100));

        var sales = (await DashboardAsync(place, ReportPeriod.Today)).Currencies;
        var products = (await ReadAsync(place, reports => reports.ProductsAsync(Request(place, ReportPeriod.Today), ProductOrder.NetSales, ComboCounting.Parts, Ct))).Products;

        sales.Select(row => (row.Figures.Currency, row.Figures.NetMinor, row.Stores[0].Figures.NetMinor)).ShouldBe([("AUD", 1000, 1000), ("USD", 1000, 1000)]);
        products.Select(row => (row.Currency, row.NetMinor)).ShouldBe([("AUD", 1000), ("USD", 1000)]);
    }

    [Fact]
    public async Task Products_go_by_sales_or_by_number_with_refunds_taken_off()
    {
        var place = await PlaceAsync(items: 3);
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(-3), 12, [new(0, 2, 5000), new(1, 9, 100)]) { Discount = 1090 });
        await SalesRows.SellAsync(sql, place, new(_today, 12, [new(0, 1, 5000), new(1, 1, 100), new(2, 3, 3000)]), order =>
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[2].Id] = 1 }, 0), _today, 12));
        await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
        {
            (await db.MenuItems.AsTracking().SingleAsync(item => item.Id == place.Items[0], Ct)).ArchivedAtUtc = DateTime.UtcNow;
            return await db.SaveChangesAsync(Ct);
        });
        await RefreshAsync();

        var bySales = await ReadAsync(place, reports => reports.ProductsAsync(Request(place, ReportPeriod.Last7Days), ProductOrder.NetSales, ComboCounting.Parts, Ct));
        var byNumber = await ReadAsync(place, reports => reports.ProductsAsync(Request(place, ReportPeriod.Last7Days), ProductOrder.Quantity, ComboCounting.Parts, Ct));

        bySales.Products.Select(row => (row.Name, row.Quantity - row.RefundedQuantity, row.NetMinor)).ShouldBe([("Item 1", 3, 14000), ("Item 3", 2, 6000), ("Item 2", 10, 910)]);
        byNumber.Products.Select(row => row.Name).ShouldBe(["Item 2", "Item 1", "Item 3"]);
    }

    [Theory]
    [InlineData(0, ReportPeriod.Today)]
    [InlineData(3, ReportPeriod.Last7Days)]
    public async Task A_combo_is_counted_as_its_parts_or_whole(int ago, ReportPeriod period)
    {
        // Two meals at 16.00 beside a burger at 14.50. One meal goes back, and of the other only the cola.
        var place = await PlaceAsync(items: 4, combos: 2);
        var day = _today.AddDays(-ago);
        await SalesRows.SellAsync(sql, place, new(day, 12, [new(0, 1, 1450), new(2, 2, 0), new(0, 2, 1341) { In = 1 }, new(1, 2, 259) { In = 1 }]), order =>
        {
            var (combo, cola) = (order.Lines[1].Id, order.Lines[3].Id);
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, OrderRefunding.WithParts(order, new Dictionary<Guid, int> { [combo] = 1 }), 0), day, 12);
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [cola] = 1 }, 0), day, 12);
        });
        // A choice of its own that costs more is the combo's own money, and so is on a row of its own. Its number stays with its parts.
        await SalesRows.SellAsync(sql, place, new(day, 12, [new(3, 1, 100), new(1, 1, 200) { In = 0 }]));
        await RefreshAsync();

        (await RowsAsync(ComboCounting.Parts)).ShouldBe([("Item 1", 3, 1, 2791), ("Item 2", 3, 2, 200), ("Item 4", 0, 0, 100)]);
        (await RowsAsync(ComboCounting.Whole)).ShouldBe([("Item 1", 1, 0, 1450), ("Item 3", 2, 1, 1341), ("Item 4", 1, 0, 300)]);

        async Task<List<(string, int, int, long)>> RowsAsync(ComboCounting combos) =>
            [.. (await ReadAsync(place, reports => reports.ProductsAsync(Request(place, period), ProductOrder.NetSales, combos, Ct))).Products
                .Select(row => (row.Name, row.Quantity, row.RefundedQuantity, row.NetMinor))];
    }

    [Fact]
    public async Task Without_sales_every_figure_is_nothing_in_the_restaurants_own_currency()
    {
        var place = await PlaceAsync();

        var sales = (await DashboardAsync(place, ReportPeriod.Today, compare: true)).Currencies.ShouldHaveSingleItem();
        var nowhere = await DashboardAsync(place with { Stores = [] }, ReportPeriod.Today);

        (sales.Figures.Currency, sales.Figures.Orders, sales.Figures.AverageOrder).ShouldBe(("USD", 0, null));
        nowhere.Currencies.ShouldHaveSingleItem().Figures.NetMinor.ShouldBe(0);
    }

    private static List<TrendPoint> Trend(Dashboard dashboard) => [.. dashboard.Currencies[0].Trend];

    private static ReportRequest Request(SalesPlace place, ReportPeriod period, DaySpan? chosen = null) => new(place.TenantId, place.Stores, period, chosen);

    private static Sale Sale(int daysAgo, int hour, long price) => new(_today.AddDays(-daysAgo), hour, [new(0, 1, price)]);

    private Task<Guid> SellAsync(SalesPlace place, int daysAgo, int hour, long price) => SalesRows.SellAsync(sql, place, Sale(daysAgo, hour, price));

    private async Task<SalesPlace> PlaceAsync(int stores = 1, int items = 2, int combos = 0)
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Austin, stores, items, combos);
        for (var index = 0; index < stores; index++)
        {
            await SetZoneAsync(place, index, "America/Chicago");
        }

        return place;
    }

    private Task<int> SetZoneAsync(SalesPlace place, int store, string zone, int closeoutHour = 4, DateTime? at = null) => SalesRows.InTenantAsync(sql, place.TenantId, async db =>
    {
        // Long ago by default, so the change is in force.
        (await db.Stores.AsTracking().SingleAsync(row => row.Id == place.Stores[store], Ct))
            .SetTradingDay(zone, closeoutHour, at ?? new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return await db.SaveChangesAsync(Ct);
    });

    private Task<Dashboard> DashboardAsync(SalesPlace place, ReportPeriod period, DaySpan? chosen = null, bool compare = false) =>
        ReadAsync(place, reports => reports.DashboardAsync(Request(place, period, chosen), compare, Ct));

    private async Task<T> ReadAsync<T>(SalesPlace place, Func<SalesReports, Task<T>> read)
    {
        await using var services = sql.CreateServices(_time, added => added.AddScoped<SalesReports>());
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(place.TenantId);
        return await read(scope.ServiceProvider.GetRequiredService<SalesReports>());
    }

    private Task RefreshAsync() => SalesRows.RefreshAsync(sql, _time);
}
