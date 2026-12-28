using Demo.Data;
using Demo.Data.Reporting;
using Demo.Features.Ordering;
using Demo.Features.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Reporting;

/// <summary>The summaries say what the orders say, after every kind of change (D12.1 (4)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SalesSummariesTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateOnly _day = new(2026, 12, 23);
    private static readonly DateOnly _next = new(2026, 12, 24);

    private static readonly Sale _sale = new(_day, 13, [new(0, 2, 2200), new(1, 1, 1000, TaxCategoryKind.NonTaxable)])
    {
        Type = OrderType.Delivery,
        Discount = 1080,
        DeliveryFee = 550,
        Tip = 200,
    };

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Every_summary_adds_up_to_what_the_orders_say()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney, stores: 2);
        await SalesRows.SellAsync(sql, place, _sale);
        await SalesRows.SellAsync(sql, place, _sale with { Hour = 19, Source = OrderSource.Kiosk, Type = OrderType.DineIn, DeliveryFee = 0 });
        await SalesRows.SellAsync(sql, place, _sale with { Store = 1 }, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9));
        await SalesRows.SellAsync(sql, place, _sale with { IsPaid = false });

        await RefreshAsync();

        await ShouldSayWhatTheOrdersSayAsync(place);
        await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
        {
            (await db.SalesDays.CountAsync(Ct)).ShouldBe(4, "two kinds in one store, a sale and a refund in the other");
            (await db.SalesHours.OrderBy(row => row.LocalHour).Select(row => row.LocalHour).ToListAsync(Ct)).ShouldBe([9, 13, 13, 19]);
            var progress = await db.SummaryProgress.SingleAsync(Ct);
            progress.RefreshedAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
            return progress;
        });
    }

    [Fact]
    public async Task A_change_builds_the_days_it_touches_again()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        var id = await SalesRows.SellAsync(sql, place, _sale);
        await SalesRows.SellAsync(sql, place, _sale with { Day = new(2026, 11, 2) });
        await RefreshAsync();
        await ExecuteAsync("UPDATE rpt.SalesDay SET Orders = 77 WHERE BusinessDate = '2026-11-02'");

        await SalesRows.ChangeAsync(sql, place, id, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9));
        await RefreshAsync();
        (await OrdersPerDayAsync(place)).ShouldBe([(new(2026, 11, 2), 77, 0), (_day, 1, 0), (_next, 0, 1)], "the day nothing happened on is left alone");

        await SalesRows.ChangeAsync(sql, place, id, order => order.Settle(order.Refunds[0], RefundStatus.Failed));
        await RefreshAsync();
        (await OrdersPerDayAsync(place)).ShouldBe([(new(2026, 11, 2), 77, 0), (_day, 1, 0)]);
    }

    [Fact]
    public async Task A_refund_that_fails_moves_the_cents_of_the_refunds_after_it()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        var id = await SalesRows.SellAsync(sql, place, new(_day, 13, [new(0, 1, 333), new(1, 1, 667, TaxCategoryKind.NonTaxable)]), order =>
        {
            SalesRows.TaxInPart(order);
            SalesRows.GiveBack(order, OrderRefunding.OfAmount(order, 200, 0), _day, 14);
        });
        await SalesRows.ChangeAsync(sql, place, id, order => SalesRows.GiveBack(order, OrderRefunding.OfAmount(order, 500, 0), _next, 9));
        await RefreshAsync();

        await SalesRows.ChangeAsync(sql, place, id, order => order.Settle(order.Refunds.Single(refund => refund.AmountMinor == 200), RefundStatus.Failed));
        await RefreshAsync();

        await ShouldSayWhatTheOrdersSayAsync(place);
    }

    [Fact]
    public async Task Cancelling_an_order_takes_its_sale_and_its_refund_out_of_both_days()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        var id = await SalesRows.SellAsync(sql, place, _sale, order => SalesRows.GiveBack(order, OrderRefunding.Everything(order), _next, 9));
        await RefreshAsync();
        (await OrdersPerDayAsync(place)).Count.ShouldBe(2);

        await ExecuteAsync($"UPDATE app.[Order] SET Status = 'Cancelled' WHERE Id = '{id}'");
        await RefreshAsync();

        (await OrdersPerDayAsync(place)).ShouldBeEmpty();
        await ShouldSayWhatTheOrdersSayAsync(place);
    }

    [Fact]
    public async Task A_change_that_is_not_committed_yet_is_picked_up_by_the_next_run()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        var early = await SalesRows.SellAsync(sql, place, _sale);
        var late = await SalesRows.SellAsync(sql, place, _sale with { Day = _next });
        await RefreshAsync();

        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        await using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync(Ct))
        {
            await ExecuteAsync($"UPDATE app.[Order] SET Status = 'Cancelled' WHERE Id = '{early}'", connection, transaction);
            // Saved after the open one, so it has the higher row version.
            await ExecuteAsync($"UPDATE app.[Order] SET Status = 'Cancelled' WHERE Id = '{late}'");
            await RefreshAsync();
            await transaction.CommitAsync(Ct);
        }

        await RefreshAsync();

        (await OrdersPerDayAsync(place)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_store_that_fails_keeps_no_other_waiting_and_its_changes_are_not_lost(bool hasRunBefore)
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney, stores: 2);
        await SalesRows.SellAsync(sql, place, _sale);
        await SalesRows.SellAsync(sql, place, _sale with { Store = 1 });
        if (hasRunBefore)
        {
            await RefreshAsync();
            await ExecuteAsync("UPDATE app.[Order] SET Instructions = 'x'; UPDATE rpt.SalesDay SET Orders = 77");
        }

        var before = await ProgressAsync();
        await ExecuteAsync($"ALTER TABLE rpt.TaxDay WITH NOCHECK ADD CONSTRAINT CK_TaxDay_Test CHECK (StoreId <> '{place.Stores[0]}')");
        try
        {
            await Should.ThrowAsync<InvalidOperationException>(RefreshAsync);

            (await ProgressAsync()).ShouldBe(before);
            var built = await SalesRows.InTenantAsync(sql, place.TenantId, db => db.SalesDays.ToDictionaryAsync(row => row.StoreId, row => row.Orders, Ct));
            built[place.Stores[1]].ShouldBe(1);
            built.GetValueOrDefault(place.Stores[0]).ShouldBe(hasRunBefore ? 77 : 0, "all of a day or nothing of it");
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE rpt.TaxDay DROP CONSTRAINT CK_TaxDay_Test");
        }

        await RefreshAsync();
        await ShouldSayWhatTheOrdersSayAsync(place);
    }

    [Fact]
    public async Task The_nightly_run_builds_the_last_seven_days_again()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _sale);
        await SalesRows.SellAsync(sql, place, _sale with { Day = new(2026, 12, 16) });
        await SalesRows.SellAsync(sql, place, _sale with { Day = new(2026, 12, 17) });
        await RefreshAsync();
        await ExecuteAsync("UPDATE rpt.SalesDay SET Orders = 77");
        await ExecuteAsync("UPDATE rpt.SalesDay SET BusinessDate = '2026-12-22' WHERE BusinessDate = '2026-12-23'");

        await RunAsync(services => services.GetRequiredService<SalesSummaryRepairJob>());

        (await OrdersPerDayAsync(place)).ShouldBe([(new(2026, 12, 16), 77, 0), (new(2026, 12, 17), 1, 0), (_day, 1, 0)], "a day that has no sales goes too");
    }

    [Fact]
    public async Task After_the_views_changed_every_day_is_built_again()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _sale with { Day = new(2025, 3, 1) });
        await RefreshAsync();
        await ExecuteAsync("UPDATE rpt.TaxDay SET TaxMinor += 1");
        await RefreshAsync();
        (await SalesRows.InTenantAsync(sql, place.TenantId, async db =>
            await db.TaxDays.SumAsync(row => row.TaxMinor, Ct) - await db.TaxEntries.SumAsync(entry => entry.TaxMinor, Ct))).ShouldBePositive();

        foreach (var operation in new Demo.Data.Migrations.RebuildSummaries().UpOperations.Cast<SqlOperation>())
        {
            await ExecuteAsync(operation.Sql);
        }

        await RefreshAsync();
        await ShouldSayWhatTheOrdersSayAsync(place);
    }

    [Fact]
    public async Task Two_runs_take_turns_at_a_restaurant()
    {
        var place = await SalesRows.AddPlaceAsync(sql, "au", TaxPresets.Sydney);
        await SalesRows.SellAsync(sql, place, _sale);
        await using var connection = await sql.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(Ct);
        await ExecuteAsync(
            $"EXEC sp_getapplock @Resource = '{SalesSummaries.LockName(place.TenantId)}', @LockMode = 'Exclusive', @LockOwner = 'Transaction'", connection, transaction);

        var run = RunAsync(services => services.GetRequiredService<SalesSummaryRepairJob>());
        await using (var waiting = new SqlCommand(
            "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND request_status = 'WAIT'", connection, transaction))
        {
            while ((int)(await waiting.ExecuteScalarAsync(Ct))! == 0)
            {
                run.IsCompleted.ShouldBeFalse();
                await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
            }
        }

        (await OrdersPerDayAsync(place)).ShouldBeEmpty();
        await transaction.CommitAsync(Ct);
        await run;
        (await OrdersPerDayAsync(place)).ShouldBe([(_day, 1, 0)]);
    }

    [Fact]
    public async Task A_restaurant_sees_its_own_summaries_only_and_cannot_change_them()
    {
        var (mine, theirs) = (await SalesRows.AddPlaceAsync(sql, "mine", TaxPresets.Sydney), await SalesRows.AddPlaceAsync(sql, "theirs", TaxPresets.Sydney));
        await SalesRows.SellAsync(sql, mine, _sale);
        await SalesRows.SellAsync(sql, theirs, _sale);
        await RefreshAsync();

        var seen = await SalesRows.InTenantAsync(sql, mine.TenantId, async db => (List<Guid>)
        [
            .. await db.SalesDays.IgnoreTenantFilter().Select(row => row.TenantId).ToListAsync(Ct),
            .. await db.SalesHours.IgnoreTenantFilter().Select(row => row.TenantId).ToListAsync(Ct),
            .. await db.ProductDays.IgnoreTenantFilter().Select(row => row.TenantId).ToListAsync(Ct),
            .. await db.TaxDays.IgnoreTenantFilter().Select(row => row.TenantId).ToListAsync(Ct),
        ]);

        seen.Count.ShouldBe(5);
        seen.Distinct().ShouldBe([mine.TenantId]);
        await using var connection = await sql.OpenAsync(DbLogin.TenantApi);
        (await Should.ThrowAsync<SqlException>(() => ExecuteAsync("DELETE FROM rpt.SalesDay", connection, null))).Number.ShouldBe(229);
    }

    /// <summary>Each summary, added up per store and day, against the view it comes from.</summary>
    private Task<bool> ShouldSayWhatTheOrdersSayAsync(SalesPlace place) => SalesRows.InTenantAsync(sql, place.TenantId, async db =>
    {
        var days = await db.SalesEntries.Select(entry => new { entry.StoreId, entry.BusinessDate }).Distinct().ToListAsync(Ct);
        foreach (var day in days)
        {
            var expected = await db.SalesEntries.Where(entry => entry.StoreId == day.StoreId && entry.BusinessDate == day.BusinessDate).Totals().SingleAsync(Ct);
            (await db.SalesDays.Where(row => row.StoreId == day.StoreId && row.BusinessDate == day.BusinessDate).Totals().SingleAsync(Ct)).ShouldBe(expected);
            (await db.SalesHours.Where(row => row.StoreId == day.StoreId && row.BusinessDate == day.BusinessDate).Totals().SingleAsync(Ct)).ShouldBe(expected);
        }

        (await db.SalesDays.Select(row => new { row.StoreId, row.BusinessDate }).Distinct().CountAsync(Ct)).ShouldBe(days.Count);
        (await db.ProductDays
            .Select(row => new { row.StoreId, row.BusinessDate, row.MenuItemId, row.SoldAsId, row.Currency, row.Quantity, row.RefundedQuantity, row.GrossMinor, row.DiscountMinor, row.RefundMinor })
            .ToListAsync(Ct)).ShouldBe(
            await db.ProductEntries.GroupBy(entry => new { entry.StoreId, entry.BusinessDate, entry.MenuItemId, entry.SoldAsId, entry.Currency })
                .Select(entries => new
                {
                    entries.Key.StoreId,
                    entries.Key.BusinessDate,
                    entries.Key.MenuItemId,
                    entries.Key.SoldAsId,
                    entries.Key.Currency,
                    Quantity = entries.Sum(entry => entry.Quantity),
                    RefundedQuantity = entries.Sum(entry => entry.RefundedQuantity),
                    GrossMinor = entries.Sum(entry => entry.GrossMinor),
                    DiscountMinor = entries.Sum(entry => entry.DiscountMinor),
                    RefundMinor = entries.Sum(entry => entry.RefundMinor),
                })
                .ToListAsync(Ct),
            ignoreOrder: true);
        (await db.TaxDays
            .Select(row => new { row.StoreId, row.BusinessDate, row.Code, row.Name, row.Rate, row.Currency, row.TaxableMinor, row.TaxMinor, row.TaxableRefundMinor, row.TaxRefundMinor })
            .ToListAsync(Ct)).ShouldBe(
            await db.TaxEntries.GroupBy(entry => new { entry.StoreId, entry.BusinessDate, entry.Code, entry.Name, entry.Rate, entry.Currency })
                .Select(entries => new
                {
                    entries.Key.StoreId,
                    entries.Key.BusinessDate,
                    entries.Key.Code,
                    entries.Key.Name,
                    entries.Key.Rate,
                    entries.Key.Currency,
                    TaxableMinor = entries.Sum(entry => entry.TaxableMinor),
                    TaxMinor = entries.Sum(entry => entry.TaxMinor),
                    TaxableRefundMinor = entries.Sum(entry => entry.TaxableRefundMinor),
                    TaxRefundMinor = entries.Sum(entry => entry.TaxRefundMinor),
                })
                .ToListAsync(Ct),
            ignoreOrder: true);
        return true;
    });

    private Task<List<(DateOnly Day, int Orders, int Refunds)>> OrdersPerDayAsync(SalesPlace place) => SalesRows.InTenantAsync(sql, place.TenantId, async db =>
        (await db.SalesDays.OrderBy(row => row.BusinessDate).Select(row => new { row.BusinessDate, row.Orders, row.Refunds }).ToListAsync(Ct))
            .ConvertAll(row => (row.BusinessDate, row.Orders, row.Refunds)));

    private async Task<string?> ProgressAsync()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT CONVERT(varchar(40), Watermark, 1) + CONVERT(varchar(40), RefreshedAtUtc, 126) FROM rpt.SummaryProgress", connection);
        return (string?)await command.ExecuteScalarAsync(Ct);
    }

    private Task RefreshAsync() => RunAsync(services => services.GetRequiredService<SalesSummariesJob>());

    private async Task RunAsync(Func<IServiceProvider, IJob> job)
    {
        await using var services = sql.CreateServices(
            _time,
            added =>
            {
                added.AddLogging();
                added.AddScoped<SalesSummaries>();
                added.AddScoped<SalesSummariesJob>();
                added.AddScoped<SalesSummaryRepairJob>();
            },
            login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        await job(scope.ServiceProvider).RunAsync(Ct);
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await ExecuteAsync(statement, connection, null);
    }

    private static async Task ExecuteAsync(string statement, SqlConnection connection, SqlTransaction? transaction)
    {
#pragma warning disable CA2100 // The statements are the tests' own.
        await using var command = new SqlCommand(statement, connection, transaction);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(Ct);
    }
}
