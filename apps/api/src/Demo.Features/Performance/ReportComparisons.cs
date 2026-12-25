using Demo.Data;
using Demo.Data.Performance;
using Demo.Features.Reporting;
using Demo.Platform.Reporting;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Performance;

/// <summary>Reads a report in three ways, one after the other, and measures each (D13.1).</summary>
public sealed class ReportComparisons(DemoDbContext db, TimeProvider timeProvider)
{
    private const int MeasuredRuns = 3;

    private static readonly ReportWay[] _ways = Enum.GetValues<ReportWay>();

    /// <summary>How many steps a comparison has: each way runs once to warm up, then three times.</summary>
    public static int Steps { get; } = _ways.Length * (1 + MeasuredRuns);

    public async Task<ComparedDatabase> DatabaseAsync(CancellationToken cancellationToken)
    {
        var (server, edition, orders) = await db.DescribeDatabaseAsync(cancellationToken);
        var builtAt = await db.SummaryProgress.Select(progress => (DateTime?)progress.RefreshedAtUtc).SingleOrDefaultAsync(cancellationToken);
        return new(server, edition, orders, builtAt);
    }

    /// <param name="request">The report and the years, which end with the last day that has sales.</param>
    /// <param name="onStep">Told how many steps are done, and what the ways that are done took.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <exception cref="TimeoutException">A query took longer than a minute.</exception>
    public async Task<ReportComparison> RunAsync(ComparisonRequest request, Action<int, IReadOnlyList<WayFigures>> onStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(onStep);
        var to = await db.SalesDays.MaxAsync(day => (DateOnly?)day.BusinessDate, cancellationToken)
            ?? throw new InvalidOperationException("There are no summaries to compare with.");
        var from = to.AddYears(-request.Years).AddDays(1);
        // One store after the other, as the reports do.
        var stores = await db.Stores.IncludeArchived().OrderBy(store => store.Name).ThenBy(store => store.Id).Select(store => store.Id).ToListAsync(cancellationToken);
        List<WayFigures> figures = [];
        List<string> expected = [];
        var step = 0;
        foreach (var way in _ways)
        {
            var warmUp = await RunOnceAsync(way, isMeasured: false);
            onStep(step, [.. figures]);
            List<Run> runs = [];
            for (var run = 0; run < MeasuredRuns; run++)
            {
                runs.Add(await RunOnceAsync(way, isMeasured: true));
                if (runs.Count < MeasuredRuns)
                {
                    onStep(step, [.. figures]);
                }
            }

            var rows = runs[^1].Rows;
            expected = way == ReportWay.Orders ? rows : expected;
            var median = runs.OrderBy(run => run.Time).ElementAt(MeasuredRuns / 2);
            figures.Add(new(way, [.. runs.Select(run => TenthsOfMs(run.Time))], median.PagesRead, warmUp.RowsRead, rows.Count, RowsThatDiffer(expected, rows)));
            onStep(step, [.. figures]);
        }

        return new(request, from, to, timeProvider.GetUtcNow().UtcDateTime, figures, await DatabaseAsync(cancellationToken));

        async Task<Run> RunOnceAsync(ReportWay way, bool isMeasured)
        {
            var sum = new Run([], TimeSpan.Zero, 0, 0);
            foreach (var store in stores)
            {
                var query = Query(request.Report, way, store, from, to);
                var useColumnstore = way != ReportWay.Orders;
                var part = isMeasured
                    ? await db.MeasureAsync(query, useColumnstore, cancellationToken)
                    : await db.CountRowsReadAsync(query, useColumnstore, cancellationToken);
                sum = new([.. sum.Rows, .. part.Rows.Select(row => $"{store}|{row}")], sum.Time + part.Time, sum.PagesRead + part.PagesRead, sum.RowsRead + part.RowsRead);
            }

            step++;
            return sum;
        }
    }

    /// <summary>How many rows one has and the other hasn't. A row with another amount counts once.</summary>
    public static int RowsThatDiffer(IReadOnlyCollection<string> expected, IReadOnlyCollection<string> actual) =>
        Math.Max(expected.Except(actual).Count(), actual.Except(expected).Count());

    private IQueryable Query(ComparedReport report, ReportWay way, Guid store, DateOnly from, DateOnly to) => (report, way) switch
    {
        (ComparedReport.Days, ReportWay.Summaries) => ByDay(db.SalesDays.Where(row => row.StoreId == store && row.BusinessDate >= from && row.BusinessDate <= to)),
        (ComparedReport.Days, _) => ByDay(db.SalesEntries.Where(row => row.StoreId == store && row.BusinessDate >= from && row.BusinessDate <= to)),
        (ComparedReport.Products, ReportWay.Summaries) => db.ProductDays
            .Where(row => row.StoreId == store && row.BusinessDate >= from && row.BusinessDate <= to).Totals(ComboCounting.Parts),
        (ComparedReport.Products, _) => db.ProductEntries
            .Where(row => row.StoreId == store && row.BusinessDate >= from && row.BusinessDate <= to).Totals(ComboCounting.Parts),
        (ComparedReport.Taxes, ReportWay.Summaries) => db.TaxDays
            .Where(row => row.StoreId == store && row.BusinessDate >= from && row.BusinessDate <= to).Totals(),
        (ComparedReport.Taxes, _) => db.TaxEntries
            .Where(row => row.StoreId == store && row.BusinessDate >= from && row.BusinessDate <= to).Totals(),
        _ => throw new ArgumentOutOfRangeException(nameof(report), report, "This report can't be compared."),
    };

    private static IQueryable ByDay<T>(IQueryable<T> rows)
        where T : SalesAmounts => rows.TotalsBy(row => new { row.Currency, row.BusinessDate });

    private static double TenthsOfMs(TimeSpan time) => time.Ticks / (TimeSpan.TicksPerMillisecond / 10) / 10.0;

    private sealed record Run(List<string> Rows, TimeSpan Time, long PagesRead, long RowsRead);
}
