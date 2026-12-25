using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Reporting;

/// <summary>
/// Builds the summary tables of the reports from the orders (D12.1 (3), (4)). A trading day of a store is always built
/// whole: its rows go and come back in one transaction, so building it twice changes nothing.
/// </summary>
public sealed partial class SalesSummaries(DemoDbContext db, TimeProvider timeProvider, ILogger<SalesSummaries> logger)
{
    /// <summary>The days of a store built in one transaction.</summary>
    private const int DaysAtOnce = 7;

    /// <summary>For one statement or one lock. The first run on a long history may need more than a request gets.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromMinutes(5);

    private static readonly byte[] _start = new byte[8];

    /// <summary>Held while days of the restaurant are built, so nothing else changes or clears them.</summary>
    public static string LockName(Guid tenantId) => $"sales-summaries:{tenantId:N}";

    /// <summary>
    /// Builds every day again on which something changed since the last run, and moves the mark for the next run when all of
    /// them are done. Returns the number of days.
    /// </summary>
    /// <exception cref="InvalidOperationException">Some days couldn't be built. The mark stays, so the next run tries them again.</exception>
    public async Task<int> RefreshAsync(CancellationToken cancellationToken)
    {
        db.Database.SetCommandTimeout(_patience);
        var started = timeProvider.GetUtcNow().UtcDateTime;
        var progress = await db.SummaryProgress.AsTracking().SingleOrDefaultAsync(cancellationToken);
        var from = progress?.Watermark ?? _start;
        // Below the oldest change that is still being saved: rows above it could be missed for good once the mark passed them.
        var to = await db.Database.SqlQuery<byte[]>($"SELECT CAST(MIN_ACTIVE_ROWVERSION() AS binary(8)) AS [Value]").SingleAsync(cancellationToken);
        var changed = await db.Database.SqlQuery<StoreDay>($"""
            SELECT o.[TenantId], o.[StoreId], o.[BusinessDate]
            FROM [app].[Order] AS o
            WHERE o.[RowVersion] >= {from} AND o.[RowVersion] < {to}
            UNION
            SELECT o.[TenantId], o.[StoreId], r.[BusinessDate]
            FROM [app].[Order] AS o
            JOIN [app].[Refund] AS r ON r.[TenantId] = o.[TenantId] AND r.[OrderId] = o.[Id]
            WHERE o.[RowVersion] >= {from} AND o.[RowVersion] < {to}
            UNION
            SELECT o.[TenantId], o.[StoreId], r.[BusinessDate]
            FROM [app].[Refund] AS r
            JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
            WHERE r.[RowVersion] >= {from} AND r.[RowVersion] < {to}
            """).ToListAsync(cancellationToken);
        await BuildAsync(changed, cancellationToken);

        if (progress is null)
        {
            db.SummaryProgress.Add(new() { Watermark = to, RefreshedAtUtc = started });
        }
        else
        {
            (progress.Watermark, progress.RefreshedAtUtc) = (to, started);
        }

        await db.SaveChangesAsync(cancellationToken);
        return changed.Count;
    }

    /// <summary>Builds every day since <paramref name="from"/> again, in case one was missed. Returns the number of days.</summary>
    /// <inheritdoc cref="RefreshAsync" path="/exception"/>
    public async Task<int> RepairAsync(DateOnly from, CancellationToken cancellationToken)
    {
        db.Database.SetCommandTimeout(_patience);
        // Also the days that only the summaries know.
        var days = await db.Database.SqlQuery<StoreDay>($"""
            SELECT o.[TenantId], o.[StoreId], o.[BusinessDate]
            FROM [app].[Order] AS o
            WHERE o.[BusinessDate] >= {from}
            UNION
            SELECT o.[TenantId], o.[StoreId], r.[BusinessDate]
            FROM [app].[Refund] AS r
            JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
            WHERE r.[BusinessDate] >= {from}
            UNION
            SELECT [TenantId], [StoreId], [BusinessDate] FROM [rpt].[SalesDay] WHERE [BusinessDate] >= {from}
            """).ToListAsync(cancellationToken);
        await BuildAsync(days, cancellationToken);
        return days.Count;
    }

    private async Task BuildAsync(List<StoreDay> days, CancellationToken cancellationToken)
    {
        var failures = new List<Exception>();
        foreach (var store in days.GroupBy(day => (day.TenantId, day.StoreId)))
        {
            foreach (var dates in store.Select(day => day.BusinessDate).Order().Chunk(DaysAtOnce))
            {
                try
                {
                    await BuildAsync(store.Key.TenantId, store.Key.StoreId, dates, cancellationToken);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    LogFailed(logger, exception, store.Key.StoreId, dates[0], dates[^1]);
                    failures.Add(exception);
                }
            }
        }

        if (failures.Count > 0)
        {
            throw new InvalidOperationException($"{failures.Count} parts of the sales summaries couldn't be built.", failures[0]);
        }
    }

    private async Task BuildAsync(Guid tenantId, Guid storeId, DateOnly[] dates, CancellationToken cancellationToken)
    {
        var days = JsonSerializer.Serialize(dates);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // The daily run may be at the same day.
        await db.LockUntilCommitAsync(LockName(tenantId), _patience, cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"""
            SET NOCOUNT ON;
            -- An order that is being saved wins; the next run comes back to these days.
            SET DEADLOCK_PRIORITY LOW;
            DECLARE @Days TABLE ([Day] date PRIMARY KEY);
            INSERT INTO @Days SELECT CAST([value] AS date) FROM OPENJSON({days});

            DELETE FROM [rpt].[SalesDay] WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days);
            DELETE FROM [rpt].[SalesHour] WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days);
            DELETE FROM [rpt].[ProductDay] WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days);
            DELETE FROM [rpt].[TaxDay] WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days);

            INSERT INTO [rpt].[SalesDay] ([TenantId], [StoreId], [BusinessDate], [Source], [Type], [Currency], [Orders], [Refunds],
                [GrossMinor], [DiscountMinor], [RefundMinor], [TaxMinor], [TaxRefundMinor], [TipMinor], [TipRefundMinor], [FeeMinor], [FeeRefundMinor])
            SELECT [TenantId], [StoreId], [BusinessDate], [Source], [Type], [Currency], SUM([Orders]), SUM([Refunds]),
                SUM([GrossMinor]), SUM([DiscountMinor]), SUM([RefundMinor]), SUM([TaxMinor]), SUM([TaxRefundMinor]),
                SUM([TipMinor]), SUM([TipRefundMinor]), SUM([FeeMinor]), SUM([FeeRefundMinor])
            FROM [rpt].[SalesEntry]
            WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days)
            GROUP BY [TenantId], [StoreId], [BusinessDate], [Source], [Type], [Currency];

            INSERT INTO [rpt].[SalesHour] ([TenantId], [StoreId], [BusinessDate], [LocalHour], [Currency], [Orders], [Refunds],
                [GrossMinor], [DiscountMinor], [RefundMinor], [TaxMinor], [TaxRefundMinor], [TipMinor], [TipRefundMinor], [FeeMinor], [FeeRefundMinor])
            SELECT [TenantId], [StoreId], [BusinessDate], [LocalHour], [Currency], SUM([Orders]), SUM([Refunds]),
                SUM([GrossMinor]), SUM([DiscountMinor]), SUM([RefundMinor]), SUM([TaxMinor]), SUM([TaxRefundMinor]),
                SUM([TipMinor]), SUM([TipRefundMinor]), SUM([FeeMinor]), SUM([FeeRefundMinor])
            FROM [rpt].[SalesEntry]
            WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days)
            GROUP BY [TenantId], [StoreId], [BusinessDate], [LocalHour], [Currency];

            INSERT INTO [rpt].[ProductDay] ([TenantId], [StoreId], [BusinessDate], [MenuItemId], [SoldAsId], [Currency],
                [Quantity], [RefundedQuantity], [GrossMinor], [DiscountMinor], [RefundMinor])
            SELECT [TenantId], [StoreId], [BusinessDate], [MenuItemId], [SoldAsId], [Currency],
                SUM([Quantity]), SUM([RefundedQuantity]), SUM([GrossMinor]), SUM([DiscountMinor]), SUM([RefundMinor])
            FROM [rpt].[ProductEntry]
            WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days)
            GROUP BY [TenantId], [StoreId], [BusinessDate], [MenuItemId], [SoldAsId], [Currency];

            INSERT INTO [rpt].[TaxDay] ([TenantId], [StoreId], [BusinessDate], [Code], [Rate], [Name], [Currency],
                [TaxableMinor], [TaxMinor], [TaxableRefundMinor], [TaxRefundMinor])
            SELECT [TenantId], [StoreId], [BusinessDate], [Code], [Rate], MAX([Name]), [Currency],
                SUM([TaxableMinor]), SUM([TaxMinor]), SUM([TaxableRefundMinor]), SUM([TaxRefundMinor])
            FROM [rpt].[TaxEntry]
            WHERE [TenantId] = {tenantId} AND [StoreId] = {storeId} AND [BusinessDate] IN (SELECT [Day] FROM @Days)
            GROUP BY [TenantId], [StoreId], [BusinessDate], [Code], [Rate], [Currency];
            """,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The sales summaries of store {StoreId} from {From} to {To} couldn't be built; the next run tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid storeId, DateOnly from, DateOnly to);

    private sealed record StoreDay
    {
        public required Guid TenantId { get; init; }

        public required Guid StoreId { get; init; }

        public required DateOnly BusinessDate { get; init; }
    }
}
