using System.Text.Json;
using Demo.Features.Ordering;
using Demo.Features.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Reporting;

/// <summary>The four reports, which come to the same as the dashboard for the same period (D12.2 (1)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class ReportsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateOnly _today = new(2026, 12, 25);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 21, 30, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("Sydney")]
    [InlineData("Chicago")]
    public async Task Every_report_comes_to_what_the_dashboard_says(string taxes)
    {
        var place = await TradeAsync(taxes == "Sydney" ? TaxPresets.Sydney : TaxPresets.Chicago);
        await SalesRows.RefreshAsync(sql, _time);
        var request = new ReportRequest(place.TenantId, place.Stores, ReportPeriod.Last7Days, null);

        var figures = (await ReadAsync(place, reports => reports.DashboardAsync(request, false, Ct))).Currencies.ShouldHaveSingleItem().Figures;
        var days = (await ReadAsync(place, reports => reports.DaysAsync(request, Ct))).Currencies.ShouldHaveSingleItem();
        var products = (await ReadAsync(place, reports => reports.ProductsAsync(request, ProductOrder.NetSales, ComboCounting.Parts, Ct))).Products;
        var combos = (await ReadAsync(place, reports => reports.ProductsAsync(request, ProductOrder.NetSales, ComboCounting.Whole, Ct))).Products;
        var tax = await ReadAsync(place, reports => reports.TaxesAsync(request, Ct));
        var given = (await ReadAsync(place, reports => reports.RefundsAsync(request, Ct))).Currencies.ShouldHaveSingleItem();

        figures.RefundMinor.ShouldBeGreaterThan(0);
        figures.DiscountMinor.ShouldBeGreaterThan(0);
        days.Total.ShouldBe(figures);
        SalesFigures.Sum(figures.Currency, days.Days.Select(day => day.Figures)).ShouldBe(figures);
        products.Sum(row => row.NetMinor).ShouldBe(figures.NetMinor);
        combos.Sum(row => row.NetMinor).ShouldBe(figures.NetMinor);
        combos.ShouldNotBe(products);
        tax.Taxes.Sum(row => row.TaxMinor - row.TaxRefundMinor).ShouldBe(figures.TaxMinor);
        given.Refunds.Sum(row => row.Count).ShouldBe(figures.Refunds);
        given.Refunds.Sum(row => row.ItemsMinor).ShouldBe(figures.RefundMinor);
        given.Discounts.Sum(row => row.AmountMinor).ShouldBe(figures.DiscountMinor);
    }

    [Fact]
    public async Task Read_live_they_say_the_same_without_the_summaries()
    {
        var place = await TradeAsync(TaxPresets.Chicago);
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(-4), 12, [new(0, 1, 800)]));
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(-9), 12, [new(0, 1, 900)]));
        // Later than it is now, so the days before don't count it.
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(-7), 22, [new(0, 1, 700)]));
        var request = new ReportRequest(place.TenantId, place.Stores, ReportPeriod.Last7Days, null);

        var live = await AllAsync(isLive: true);
        await SalesRows.RefreshAsync(sql, _time);
        var summed = await AllAsync(isLive: false);

        live.ShouldBe(summed);

        async Task<string> AllAsync(bool isLive)
        {
            var dashboard = await ReadAsync(place, reports => reports.DashboardAsync(request, true, Ct), isLive);
            dashboard.Currencies.ShouldHaveSingleItem().Before.ShouldNotBeNull().GrossMinor.ShouldBe(900);
            dashboard.ChangesUpToUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
            return JsonSerializer.Serialize(new object[]
            {
                dashboard with { Stores = [], ChangesUpToUtc = null },
                await ReadAsync(place, reports => reports.DaysAsync(request, Ct), isLive) with { ChangesUpToUtc = null },
                await ReadAsync(place, reports => reports.ProductsAsync(request, ProductOrder.NetSales, ComboCounting.Parts, Ct), isLive) with { ChangesUpToUtc = null },
                await ReadAsync(place, reports => reports.TaxesAsync(request, Ct), isLive) with { ChangesUpToUtc = null },
            });
        }
    }

    [Fact]
    public async Task Sales_by_day_have_every_day_so_far()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Austin);
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(-3), 12, [new(0, 2, 1000)]));
        await SalesRows.SellAsync(sql, place, new(_today, 12, [new(0, 1, 500)]));
        await SalesRows.RefreshAsync(sql, _time);

        // It is still the 25th in the store, though tomorrow can be chosen.
        var report = await ReadAsync(place, reports => reports.DaysAsync(
            new(place.TenantId, place.Stores, ReportPeriod.Custom, new(_today.AddDays(-3), _today.AddDays(1))), Ct));

        report.ChangesUpToUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
        report.Currencies.ShouldHaveSingleItem().Days.Select(day => (day.Day, day.Figures.NetMinor))
            .ShouldBe([(_today.AddDays(-3), 2000), (_today.AddDays(-2), 0), (_today.AddDays(-1), 0), (_today, 500)]);
    }

    [Fact]
    public async Task Stores_in_different_time_zones_end_on_the_latest_of_their_todays()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Austin, stores: 2);
        await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
        {
            var store = await db.Stores.AsTracking().SingleAsync(row => row.Id == place.Stores[1], Ct);
            // Long ago, so the change is in force.
            store.SetTradingDay("Pacific/Auckland", store.CloseoutHour, new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return await db.SaveChangesAsync(Ct);
        });
        // It is already the 26th there.
        await SalesRows.SellAsync(sql, place, new(_today, 9, [new(0, 1, 1000)]));
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(1), 9, [new(0, 1, 2000)]) { Store = 1 });

        var report = await ReadAsync(place, reports => reports.DaysAsync(new(place.TenantId, place.Stores, ReportPeriod.Today, null), Ct));

        report.Currencies.ShouldHaveSingleItem().Days.Select(day => (day.Day, day.Figures.NetMinor)).ShouldBe([(_today, 1000), (_today.AddDays(1), 2000)]);
    }

    [Fact]
    public async Task No_report_adds_up_two_currencies()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Austin);
        foreach (var taxes in new[] { TaxPresets.Austin, TaxPresets.Sydney })
        {
            var sale = new Sale(_today, 12, [new(0, 1, 2200)]) { Discount = 1100, Discounts = [Discount(OrderDiscountKind.PromoCode, 1100)] };
            await SalesRows.SellAsync(sql, place with { Taxes = taxes }, sale, order =>
                SalesRows.GiveBack(order, OrderRefunding.Everything(order), _today, 13, RefundReason.Late));
        }

        var request = new ReportRequest(place.TenantId, place.Stores, ReportPeriod.Today, null);
        var days = await ReadAsync(place, reports => reports.DaysAsync(request, Ct));
        var tax = await ReadAsync(place, reports => reports.TaxesAsync(request, Ct));
        var given = await ReadAsync(place, reports => reports.RefundsAsync(request, Ct));

        days.Currencies.Select(row => (row.Total.Currency, row.Total.GrossMinor)).ShouldBe([("AUD", 2000), ("USD", 2200)]);
        tax.Taxes.Select(row => (row.Currency, row.TaxMinor)).ShouldBe([("AUD", 100), ("USD", 91)]);
        given.Currencies.Select(row => (row.Currency, row.Refunds.Single().ItemsMinor, row.Discounts.Single().AmountMinor))
            .ShouldBe([("AUD", 1000, 1000), ("USD", 1100, 1100)]);
    }

    [Fact]
    public async Task Refunds_go_by_reason_and_discounts_by_code_or_staff()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Austin);
        var both = new Sale(_today, 12, [new(0, 1, 10000)]) { Discount = 1000, Tip = 300, DeliveryFee = 500 };
        await SalesRows.SellAsync(sql, place, both with { Discounts = [Discount(OrderDiscountKind.PromoCode, 600), Discount(OrderDiscountKind.Comp, 400)] }, order =>
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _today, 13, RefundReason.Late));
        await SalesRows.SellAsync(sql, place, new(_today.AddDays(-5), 12, [new(0, 1, 2000)]), order =>
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[0].Id] = 1 }, 0), _today, 13, RefundReason.Late));
        // What the provider refused didn't go back.
        await SalesRows.SellAsync(sql, place, both, order =>
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _today, 13, RefundReason.Quality).Status = RefundStatus.Failed);

        var given = (await ReadAsync(place, reports => reports.RefundsAsync(new(place.TenantId, place.Stores, ReportPeriod.Today, null), Ct)))
            .Currencies.ShouldHaveSingleItem();

        var late = given.Refunds.ShouldHaveSingleItem();
        (late.Reason, late.Count, late.ItemsMinor, late.FeesMinor, late.TipMinor).ShouldBe((RefundReason.Late, 2, 9000 + 2000, 500, 300));
        // 8.25% of the items and the delivery fee, and of the second order's item.
        late.TaxMinor.ShouldBe(784 + 165);
        late.TotalMinor.ShouldBe(11000 + 500 + 300 + 949);
        given.Discounts.Select(row => (row.Kind, row.Code, row.Count, row.AmountMinor))
            .ShouldBe([(OrderDiscountKind.PromoCode, "TEN", 2, 1600), (OrderDiscountKind.Comp, null, 1, 400)]);
    }

    [Fact]
    public async Task A_discount_on_prices_with_tax_inside_is_shared_to_the_cent()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, new(_today, 12, [new(0, 1, 5000)])
        {
            Discount = 1000,
            Discounts = [Discount(OrderDiscountKind.PromoCode, 333), Discount(OrderDiscountKind.PromoCode, 333, "B"), Discount(OrderDiscountKind.Comp, 334)],
        });

        var given = (await ReadAsync(place, reports => reports.RefundsAsync(new(place.TenantId, place.Stores, ReportPeriod.Today, null), Ct)))
            .Currencies.ShouldHaveSingleItem();

        // 10.00 with 10% inside is 9.09 without.
        given.Discounts.Sum(row => row.AmountMinor).ShouldBe(909);
        given.Discounts.ShouldAllBe(row => row.AmountMinor >= 302 && row.AmountMinor <= 304);
    }

    [Fact]
    public async Task Taxes_say_what_was_collected_what_went_back_and_on_how_much()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", TaxPresets.Austin);
        await SalesRows.SellAsync(sql, place, new(_today, 12, [new(0, 2, 10000)]), order =>
            SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[0].Id] = 1 }, 0), _today, 13));

        var tax = (await ReadAsync(place, reports => reports.TaxesAsync(new(place.TenantId, place.Stores, ReportPeriod.Today, null), Ct)))
            .Taxes.ShouldHaveSingleItem();

        (tax.TaxableMinor, tax.TaxMinor, tax.TaxableRefundMinor, tax.TaxRefundMinor).ShouldBe((20000, 1650, 10000, 825));
    }

    private static OrderDiscount Discount(OrderDiscountKind kind, long amount, string code = "TEN") => new()
    {
        Kind = kind,
        Code = kind == OrderDiscountKind.PromoCode ? code : null,
        Reason = kind == OrderDiscountKind.Comp ? "Waited an hour" : null,
        AmountMinor = amount,
        CreatedAtUtc = DateTime.UtcNow,
    };

    /// <summary>Sales and refunds on days the orders and the summaries answer for, in two stores.</summary>
    private async Task<SalesPlace> TradeAsync(TaxPreset taxes)
    {
        var place = await SalesRows.AddPlaceAsync(sql, "shop", taxes, stores: 2, items: 3, combos: 1);
        for (var ago = 0; ago < 9; ago++)
        {
            var sale = new Sale(_today.AddDays(-ago), 12, [new(0, 2, 1337), new(1, 1, 999), new(2, 2, 0), new(0, 2, 801) { In = 2 }, new(1, 2, 402) { In = 2 }])
            {
                Store = ago % 2,
                Discount = 101 * (ago % 3),
                Tip = 250,
                DeliveryFee = 499,
                Surcharge = 77,
            };
            await SalesRows.SellAsync(sql, place, sale, order =>
            {
                if (ago % 2 == 0)
                {
                    SalesRows.GiveBack(order, OrderRefunding.OfLines(order, new Dictionary<Guid, int> { [order.Lines[0].Id] = 1, [order.Lines[3].Id] = 1 }, 50), sale.Day, 14);
                }
            });
        }

        // Neither a cancelled order nor a second payment that came too late is trade.
        var cancelled = new Sale(_today, 12, [new(0, 1, 5000)]) { Discount = 500 };
        await SalesRows.SellAsync(sql, place, cancelled, order =>
        {
            SalesRows.GiveBack(order, OrderRefunding.Everything(order), _today, 14);
            order.CancelPaid(_time.GetUtcNow().UtcDateTime, ActorType.System, null);
        });
        var paidTwice = await SalesRows.SellAsync(sql, place, new(_today, 12, [new(0, 1, 700)]));
        await SalesRows.ChangeAsync(sql, place, paidTwice, order =>
            order.Payments.Add(new() { Provider = "test", ProviderPaymentId = "late", AmountMinor = order.TotalMinor, Status = PaymentState.Succeeded }));
        await SalesRows.ChangeAsync(sql, place, paidTwice, order =>
            order.ReturnUnused(order.Payments.Single(payment => payment.ProviderPaymentId == "late"), new(_today, 14)));
        return place;
    }

    private async Task<T> ReadAsync<T>(SalesPlace place, Func<SalesReports, Task<T>> read, bool isLive = false)
    {
        await using var services = sql.CreateServices(_time, added => added.AddScoped<SalesReports>().Configure<ReportOptions>(options => options.ReadLive = isLive));
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(place.TenantId);
        return await read(scope.ServiceProvider.GetRequiredService<SalesReports>());
    }
}
