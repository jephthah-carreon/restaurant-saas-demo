using Demo.Data;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Features.Reporting;

/// <summary>
/// Reads the dashboard and the reports: today and yesterday from the orders, older days from the summaries (D12.1 (5)).
/// </summary>
/// <remarks>
/// It asks for one store at a time. The indexes lead with the store, and the server scans the whole restaurant when a
/// query names several (measured in docs/report-speed.md).
/// </remarks>
public sealed partial class SalesReports(DemoDbContext db, TimeProvider timeProvider, IOptions<ReportOptions> options)
{
    /// <summary>A Sunday, to count weekdays from in SQL whatever the server takes for the first day of a week.</summary>
    private static readonly DateOnly _sunday = new(2000, 1, 2);

    /// <param name="request">What it is about.</param>
    /// <param name="compare">Also reads the days before; the period has to have them.</param>
    /// <param name="cancellationToken">Stops it.</param>
    public async Task<Dashboard> DashboardAsync(ReportRequest request, bool compare, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var stores = await db.ReportStoresAsync(request, nowUtc, options.Value.ReadLive, cancellationToken);
        var summedUpTo = await SummedUpToAsync(cancellationToken);
        var canCompare = compare && stores.All(store => HasDaysBefore(store, summedUpTo));
        List<DaySales> days = [];
        List<HourSales> hours = [];
        List<SalesFigures> before = [];
        List<TaxFigures> taxes = [];
        foreach (var store in stores)
        {
            if (store.Live is { } live)
            {
                var rows = await db.SalesEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= live.From && row.BusinessDate <= live.To)
                    .TotalsBy(row => new { row.Currency, row.BusinessDate, row.LocalHour, row.Source, row.Type })
                    .ToListAsync(cancellationToken);
                days.AddRange(rows.Select(row => new DaySales(store, row.Key.BusinessDate, row.Key.Source, row.Key.Type, row.Figures)));
                hours.AddRange(rows.Select(row => new HourSales(store, new(row.Key.BusinessDate.DayOfWeek, row.Key.LocalHour), row.Figures)));
            }

            if (store.Summed is { } summed)
            {
                var rows = await db.SalesDays.Where(row => row.StoreId == store.Id && row.BusinessDate >= summed.From && row.BusinessDate <= summed.To)
                    .TotalsBy(row => new { row.Currency, row.BusinessDate, row.Source, row.Type })
                    .ToListAsync(cancellationToken);
                days.AddRange(rows.Select(row => new DaySales(store, row.Key.BusinessDate, row.Key.Source, row.Key.Type, row.Figures)));
                var byHour = await db.SalesHours.Where(row => row.StoreId == store.Id && row.BusinessDate >= summed.From && row.BusinessDate <= summed.To)
                    .TotalsBy(row => new { row.Currency, Weekday = EF.Functions.DateDiffDay(_sunday, row.BusinessDate) % 7, row.LocalHour })
                    .ToListAsync(cancellationToken);
                hours.AddRange(byHour.Select(row => new HourSales(store, new((DayOfWeek)row.Key.Weekday, row.Key.LocalHour), row.Figures)));
            }

            if (canCompare)
            {
                before.AddRange(await BeforeAsync(store, cancellationToken));
            }

            taxes.AddRange(await TaxesAsync(store, cancellationToken));
        }

        var span = Span(stores, nowUtc);
        var step = stores.Count == 0 ? TrendStep.Day : stores.Max(store => TrendSteps.For(store.Days.Span));
        var currencies = (await CurrenciesAsync(request, days.Select(row => row.Figures.Currency), cancellationToken)).Select(currency =>
        {
            var sold = days.Where(row => row.Figures.Currency == currency).ToList();
            var byHour = hours.Where(row => row.Figures.Currency == currency).ToList();
            return new CurrencySales(
                SalesFigures.Sum(currency, sold.Select(row => row.Figures)),
                canCompare ? SalesFigures.Sum(currency, before.Where(row => row.Currency == currency)) : null,
                step == TrendStep.Hour ? HourTrend(currency, span.From, stores, byHour) : DayTrend(currency, span, step, stores, sold),
                By(currency, sold, row => row.Source),
                By(currency, sold, row => row.Type),
                [.. stores.Select(store => new SalesGroup<Guid>
                {
                    Key = store.Id,
                    Figures = SalesFigures.Sum(currency, sold.Where(row => row.Store == store).Select(row => row.Figures)),
                })],
                [.. byHour.GroupBy(row => row.Hour).OrderBy(group => group.Key.Weekday).ThenBy(group => group.Key.Hour).Select(group => new SalesGroup<WeekdayHour>
                {
                    Key = group.Key,
                    Figures = SalesFigures.Sum(currency, group.Select(row => row.Figures)),
                })],
                SumTaxes(taxes.Where(row => row.Currency == currency)));
        });
        return new(span.From, span.To, stores, step, ChangesUpTo(stores, nowUtc, summedUpTo), [.. currencies]);
    }

    /// <summary>What was sold of every product with sales or refunds in the period, the most first.</summary>
    public async Task<ProductSales> ProductsAsync(ReportRequest request, ProductOrder order, ComboCounting combos, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var stores = await db.ReportStoresAsync(request, nowUtc, options.Value.ReadLive, cancellationToken);
        var summedUpTo = await SummedUpToAsync(cancellationToken);
        List<ProductFigures> rows = [];
        foreach (var store in stores)
        {
            if (store.Live is { } live)
            {
                rows.AddRange(await db.ProductEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= live.From && row.BusinessDate <= live.To)
                    .Totals(combos).ToListAsync(cancellationToken));
            }

            if (store.Summed is { } summed)
            {
                rows.AddRange(await db.ProductDays.Where(row => row.StoreId == store.Id && row.BusinessDate >= summed.From && row.BusinessDate <= summed.To)
                    .Totals(combos).ToListAsync(cancellationToken));
            }
        }

        // An item keeps its row when it is archived, so every one has a name.
        var items = await db.MenuItems.IncludeArchived().Select(item => new { item.Id, item.Name, item.Kind }).ToDictionaryAsync(item => item.Id, cancellationToken);
        var products = rows.GroupBy(row => (row.MenuItemId, row.Currency))
            .Select(group =>
            {
                var item = items[group.Key.MenuItemId];
                // Its parts have been counted, so a combo adds only the money of its own choices.
                var isCounted = combos == ComboCounting.Whole || item.Kind != MenuItemKind.Combo;
                return new ProductFigures
                {
                    Currency = group.Key.Currency,
                    MenuItemId = group.Key.MenuItemId,
                    Name = item.Name,
                    Quantity = isCounted ? group.Sum(row => row.Quantity) : 0,
                    RefundedQuantity = isCounted ? group.Sum(row => row.RefundedQuantity) : 0,
                    GrossMinor = group.Sum(row => row.GrossMinor),
                    DiscountMinor = group.Sum(row => row.DiscountMinor),
                    RefundMinor = group.Sum(row => row.RefundMinor),
                };
            })
            .Where(product => product is not { Quantity: 0, RefundedQuantity: 0, GrossMinor: 0, RefundMinor: 0 })
            .OrderBy(product => product.Currency, StringComparer.Ordinal)
            .ThenByDescending(product => order == ProductOrder.NetSales ? product.NetMinor : product.Quantity - product.RefundedQuantity)
            .ThenBy(product => product.Name, StringComparer.Ordinal).ThenBy(product => product.MenuItemId);
        var span = Span(stores, nowUtc);
        return new(span.From, span.To, ChangesUpTo(stores, nowUtc, summedUpTo), [.. products]);
    }

    /// <summary>The currencies something was sold in, and always the restaurant's own.</summary>
    private async Task<IEnumerable<string>> CurrenciesAsync(ReportRequest request, IEnumerable<string> sold, CancellationToken cancellationToken)
    {
        var own = await db.Tenants.Where(tenant => tenant.Id == request.TenantId).Select(tenant => tenant.Currency).SingleAsync(cancellationToken);
        return sold.Append(own).Distinct().Order(StringComparer.Ordinal);
    }

    private Task<DateTime?> SummedUpToAsync(CancellationToken cancellationToken) =>
        db.SummaryProgress.Select(progress => (DateTime?)progress.RefreshedAtUtc).SingleOrDefaultAsync(cancellationToken);

    /// <summary>All days of the stores, which differ a little when their time zones do.</summary>
    private static DaySpan Span(IReadOnlyList<ReportStore> stores, DateTime nowUtc) => stores.Count == 0
        ? new(DateOnly.FromDateTime(nowUtc), DateOnly.FromDateTime(nowUtc))
        : new(stores.Min(store => store.Days.Span.From), stores.Max(store => store.Days.Span.To));

    private static List<SalesGroup<TKey>> By<TKey>(string currency, List<DaySales> sold, Func<DaySales, TKey> key)
        where TKey : struct => [.. sold.GroupBy(key).OrderBy(group => group.Key).Select(group => new SalesGroup<TKey>
        {
            Key = group.Key,
            Figures = SalesFigures.Sum(currency, group.Select(row => row.Figures)),
        })];

    private static List<TrendPoint> DayTrend(string currency, DaySpan span, TrendStep step, IReadOnlyList<ReportStore> stores, List<DaySales> sold)
    {
        var byStep = sold.ToLookup(row => StartOf(row.Day), row => row.Figures);
        List<TrendPoint> points = [];
        for (var start = StartOf(span.From); start <= span.To && stores.Any(store => start <= store.Now.BusinessDate); start = Next(start))
        {
            var last = Next(start).AddDays(-1);
            var isPartial = stores.Any(store => start < store.Days.Span.From || last > store.Days.Span.To || last >= store.Now.BusinessDate);
            points.Add(new(start < span.From ? span.From : start, null, isPartial, SalesFigures.Sum(currency, byStep[start])));
        }

        return points;

        DateOnly StartOf(DateOnly day) => step == TrendStep.Month ? new(day.Year, day.Month, 1) : day;
        DateOnly Next(DateOnly start) => step == TrendStep.Month ? start.AddMonths(1) : start.AddDays(1);
    }

    /// <summary>The hours of one trading day in the order they come, up to the one it is now when the day isn't over.</summary>
    private static List<TrendPoint> HourTrend(string currency, DateOnly day, IReadOnlyList<ReportStore> stores, List<HourSales> sold)
    {
        if (stores.All(store => store.Now.BusinessDate < day))
        {
            return [];
        }

        var first = stores.Min(store => store.StartsAt);
        var byHour = sold.ToLookup(row => row.Hour.Hour, row => row.Figures);
        var open = stores.Where(store => store.Days.Span.To >= store.Now.BusinessDate)
            .Select(store => store.Now.BusinessDate < day ? -1 : store.HoursInto(first)).ToList();
        // A store whose day is over has all 24.
        var last = open.Count < stores.Count ? 23 : open.Concat(sold.Select(row => (row.Hour.Hour - first + 24) % 24)).Append(0).Max();
        return [.. Enumerable.Range(0, last + 1).Select(into =>
        {
            var hour = (first + into) % 24;
            return new TrendPoint(day, hour, open.Exists(now => now <= into), SalesFigures.Sum(currency, byHour[hour]));
        })];
    }

    private static List<TaxFigures> SumTaxes(IEnumerable<TaxFigures> rows) => [.. rows
        .GroupBy(row => (row.Currency, row.Code, row.Rate))
        .Select(group => new TaxFigures
        {
            Currency = group.Key.Currency,
            Code = group.Key.Code,
            Rate = group.Key.Rate,
            Name = group.Last().Name,
            TaxableMinor = group.Sum(row => row.TaxableMinor),
            TaxMinor = group.Sum(row => row.TaxMinor),
            TaxableRefundMinor = group.Sum(row => row.TaxableRefundMinor),
            TaxRefundMinor = group.Sum(row => row.TaxRefundMinor),
        })
        .OrderBy(tax => tax.Name, StringComparer.Ordinal).ThenBy(tax => tax.Rate)];

    /// <summary>The figures of the days a store is compared with. They are always older than yesterday, so the summaries have them.</summary>
    private Task<List<SalesFigures>> BeforeAsync(ReportStore store, CancellationToken cancellationToken)
    {
        var before = store.Days.Before ?? throw new InvalidOperationException("Chosen days have nothing to be compared with.");
        if (store.ReadLive)
        {
            var orders = db.SalesEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= before.From && row.BusinessDate <= before.To);
            if (store.Days.EndsAtThisHour)
            {
                var into = store.HoursInto(store.LastBeforeStartsAt);
                orders = orders.Where(row => row.BusinessDate < before.To || (row.LocalHour - store.LastBeforeStartsAt + 24) % 24 <= into);
            }

            return orders.Totals().ToListAsync(cancellationToken);
        }

        var rows = db.SalesHours.Where(row => row.StoreId == store.Id && row.BusinessDate >= before.From && row.BusinessDate <= before.To);
        if (store.Days.EndsAtThisHour)
        {
            var into = store.HoursInto(store.LastBeforeStartsAt);
            rows = rows.Where(row => row.BusinessDate < before.To || (row.LocalHour - store.LastBeforeStartsAt + 24) % 24 <= into);
        }

        return rows.Totals().ToListAsync(cancellationToken);
    }

    private async Task<List<TaxFigures>> TaxesAsync(ReportStore store, CancellationToken cancellationToken)
    {
        List<TaxFigures> taxes = [];
        if (store.Summed is { } summed)
        {
            taxes.AddRange(await db.TaxDays.Where(row => row.StoreId == store.Id && row.BusinessDate >= summed.From && row.BusinessDate <= summed.To)
                .Totals().ToListAsync(cancellationToken));
        }

        if (store.Live is { } live)
        {
            taxes.AddRange(await db.TaxEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= live.From && row.BusinessDate <= live.To)
                .Totals().ToListAsync(cancellationToken));
        }

        return taxes;
    }

    /// <summary>Now when all of it was read from the orders, otherwise what the summaries have (D12.1 (6)).</summary>
    private static DateTime? ChangesUpTo(IReadOnlyList<ReportStore> stores, DateTime nowUtc, DateTime? summedUpTo) =>
        stores.All(store => store.Summed is null) ? nowUtc : summedUpTo;

    /// <summary>The summaries were brought up to date after the last day to compare with was over, whatever the time zone.</summary>
    private static bool HasDaysBefore(ReportStore store, DateTime? summedUpTo) =>
        store.Days.Before is { } before && (store.ReadLive || (summedUpTo is { } at && DateOnly.FromDateTime(at) > before.To.AddDays(2)));

    private sealed record DaySales(ReportStore Store, DateOnly Day, OrderSource Source, OrderType Type, SalesFigures Figures);

    private sealed record HourSales(ReportStore Store, WeekdayHour Hour, SalesFigures Figures);
}
