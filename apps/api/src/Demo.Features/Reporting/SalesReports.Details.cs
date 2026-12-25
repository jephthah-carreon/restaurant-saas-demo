using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Reporting;

/// <summary>
/// The reports behind the dashboard. For the same period and stores they come to the same, once the summaries have caught up.
/// </summary>
public sealed partial class SalesReports
{
    public async Task<DayReport> DaysAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var stores = await db.ReportStoresAsync(request, nowUtc, options.Value.ReadLive, cancellationToken);
        var summedUpTo = await SummedUpToAsync(cancellationToken);
        List<DayFigures> sold = [];
        foreach (var store in stores)
        {
            if (store.Live is { } live)
            {
                var rows = await db.SalesEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= live.From && row.BusinessDate <= live.To)
                    .TotalsBy(row => new { row.Currency, row.BusinessDate }).ToListAsync(cancellationToken);
                sold.AddRange(rows.Select(row => new DayFigures(row.Key.BusinessDate, row.Figures)));
            }

            if (store.Summed is { } summed)
            {
                var rows = await db.SalesDays.Where(row => row.StoreId == store.Id && row.BusinessDate >= summed.From && row.BusinessDate <= summed.To)
                    .TotalsBy(row => new { row.Currency, row.BusinessDate }).ToListAsync(cancellationToken);
                sold.AddRange(rows.Select(row => new DayFigures(row.Key.BusinessDate, row.Figures)));
            }
        }

        var span = Span(stores, nowUtc);
        var today = stores.Count == 0 ? span.From : stores.Max(store => store.Now.BusinessDate);
        var days = Enumerable.Range(0, span.Days).Select(span.From.AddDays).TakeWhile(day => day <= today).ToList();
        var currencies = (await CurrenciesAsync(request, sold.Select(row => row.Figures.Currency), cancellationToken)).Select(currency =>
        {
            var byDay = sold.Where(row => row.Figures.Currency == currency).ToLookup(row => row.Day, row => row.Figures);
            return new CurrencyDays(
                SalesFigures.Sum(currency, byDay.SelectMany(day => day)),
                [.. days.Select(day => new DayFigures(day, SalesFigures.Sum(currency, byDay[day])))]);
        });
        return new(span.From, span.To, ChangesUpTo(stores, nowUtc, summedUpTo), [.. currencies]);
    }

    public async Task<TaxReport> TaxesAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var stores = await db.ReportStoresAsync(request, nowUtc, options.Value.ReadLive, cancellationToken);
        var summedUpTo = await SummedUpToAsync(cancellationToken);
        List<TaxFigures> taxes = [];
        foreach (var store in stores)
        {
            taxes.AddRange(await TaxesAsync(store, cancellationToken));
        }

        var span = Span(stores, nowUtc);
        return new(
            span.From,
            span.To,
            ChangesUpTo(stores, nowUtc, summedUpTo),
            [.. taxes.GroupBy(tax => tax.Currency).OrderBy(group => group.Key, StringComparer.Ordinal).SelectMany(SumTaxes)]);
    }

    /// <summary>
    /// What went back and what was taken off. No summary has the reasons, so all of it is read from the orders, and changes of
    /// the last minutes can be in it before the dashboard has them.
    /// </summary>
    public async Task<RefundReport> RefundsAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var stores = await db.ReportStoresAsync(request, nowUtc, options.Value.ReadLive, cancellationToken);
        List<RefundFigures> refunds = [];
        List<DiscountFigures> discounts = [];
        foreach (var store in stores)
        {
            var (from, to) = (store.Days.Span.From, store.Days.Span.To);
            refunds.AddRange(await db.RefundEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= from && row.BusinessDate <= to)
                .GroupBy(row => new { row.Currency, row.Reason })
                .Select(group => new RefundFigures
                {
                    Currency = group.Key.Currency,
                    Reason = group.Key.Reason,
                    Count = group.Count(),
                    ItemsMinor = group.Sum(row => row.ItemsMinor),
                    FeesMinor = group.Sum(row => row.FeesMinor),
                    TaxMinor = group.Sum(row => row.TaxMinor),
                    TipMinor = group.Sum(row => row.TipMinor),
                })
                .ToListAsync(cancellationToken));
            discounts.AddRange(await db.DiscountEntries.Where(row => row.StoreId == store.Id && row.BusinessDate >= from && row.BusinessDate <= to)
                .GroupBy(row => new { row.Currency, row.Kind, row.Code })
                .Select(group => new DiscountFigures
                {
                    Currency = group.Key.Currency,
                    Kind = group.Key.Kind,
                    Code = group.Key.Code,
                    Count = group.Count(),
                    AmountMinor = group.Sum(row => row.AmountMinor),
                })
                .ToListAsync(cancellationToken));
        }

        var span = Span(stores, nowUtc);
        var currencies = await CurrenciesAsync(request, refunds.Select(row => row.Currency).Concat(discounts.Select(row => row.Currency)), cancellationToken);
        return new(span.From, span.To, nowUtc, [.. currencies.Select(currency => new CurrencyRefunds(
            currency,
            [.. refunds.Where(row => row.Currency == currency).GroupBy(row => row.Reason).Select(group => new RefundFigures
            {
                Currency = currency,
                Reason = group.Key,
                Count = group.Sum(row => row.Count),
                ItemsMinor = group.Sum(row => row.ItemsMinor),
                FeesMinor = group.Sum(row => row.FeesMinor),
                TaxMinor = group.Sum(row => row.TaxMinor),
                TipMinor = group.Sum(row => row.TipMinor),
            }).OrderByDescending(row => row.TotalMinor).ThenBy(row => row.Reason)],
            [.. discounts.Where(row => row.Currency == currency).GroupBy(row => (row.Kind, row.Code)).Select(group => new DiscountFigures
            {
                Currency = currency,
                Kind = group.Key.Kind,
                Code = group.Key.Code,
                Count = group.Sum(row => row.Count),
                AmountMinor = group.Sum(row => row.AmountMinor),
            }).OrderBy(row => row.Kind).ThenByDescending(row => row.AmountMinor).ThenBy(row => row.Code, StringComparer.Ordinal)]))]);
    }
}
