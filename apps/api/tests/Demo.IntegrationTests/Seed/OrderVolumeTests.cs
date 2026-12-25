using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Reporting;
using Demo.Seed.Volume;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>The large restaurant for measuring the reports (D13.1), here with a small number of orders.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class OrderVolumeTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int Orders = 3000;

    private static readonly int[] _tips = [10, 15, 20];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_same_seed_makes_the_same_orders_and_the_database_accepts_each(bool pricesIncludeTax)
    {
        var first = await SeedAsync(pricesIncludeTax);
        var stored = await StoredAsync();
        var untrusted = await UntrustedAsync();
        await sql.ResetAsync();
        var again = await SeedAsync(pricesIncludeTax);

        first.Orders.ShouldBe(Orders);
        first.Lines.ShouldBeInRange(Orders * 23 / 10, Orders * 27 / 10);
        first.RefundedMinor.ShouldBeGreaterThan(0);
        stored.ShouldBe(first);
        // A row that skipped the checks would leave them untrusted.
        untrusted.ShouldBe(0);
        again.ShouldBe(first);
    }

    [Fact]
    public async Task Another_seed_makes_other_orders()
    {
        var first = await SeedAsync(pricesIncludeTax: false);
        await sql.ResetAsync();

        (await SeedAsync(pricesIncludeTax: false, seed: 7)).TotalMinor.ShouldNotBe(first.TotalMinor);
    }

    [Fact]
    public async Task Weekends_lunch_dinner_july_and_december_are_busier()
    {
        await SeedAsync(pricesIncludeTax: false, orders: 6000, days: 365);

        await InVolumeAsync(async db =>
        {
            var orders = await db.Orders.Select(order => new { order.BusinessDate, order.LocalHour }).ToListAsync(Ct);
            On(DayOfWeek.Saturday).ShouldBeGreaterThan(On(DayOfWeek.Monday) * 3 / 2);
            var quiet = orders.Count(order => order.LocalHour is 15 or 16);
            orders.Count(order => order.LocalHour is 12 or 13).ShouldBeGreaterThan(quiet * 3);
            orders.Count(order => order.LocalHour is 18 or 19).ShouldBeGreaterThan(quiet * 3);
            In(7).ShouldBeGreaterThan(In(2));
            In(12).ShouldBeGreaterThan(In(11));
            return true;

            // Per day, since the last day is before the end of December.
            double In(int month)
            {
                var days = orders.Where(order => order.BusinessDate.Month == month).GroupBy(order => order.BusinessDate).ToList();
                return days.Average(day => day.Count());
            }

            int On(DayOfWeek day) => orders.Count(order => order.BusinessDate.DayOfWeek == day);
        });
    }

    [Theory]
    [InlineData(false, 10, 0)]
    [InlineData(true, null, 3000)]
    public async Task Discounts_and_tips_are_what_checkout_gives(bool pricesIncludeTax, int? percentOff, long minimum)
    {
        await SeedAsync(pricesIncludeTax);

        var orders = await InVolumeAsync(db => db.Orders.Select(order => new { order.SubtotalMinor, order.DiscountMinor, order.TipMinor }).ToListAsync(Ct));
        (await InVolumeAsync(db => db.MenuItems.Where(item => item.Kind == MenuItemKind.Combo).AnyAsync(item => db.Set<OrderLine>().Any(line => line.MenuItemId == item.Id), Ct))).ShouldBeFalse();
        var discounted = orders.Where(order => order.DiscountMinor > 0).ToList();
        discounted.Count.ShouldBeGreaterThan(20);
        discounted.Where(order => order.SubtotalMinor < minimum
            || order.DiscountMinor != (percentOff is { } percent ? Percent(order.SubtotalMinor, percent) : 500)).ShouldBeEmpty();
        orders.Where(order => order.TipMinor != 0
            && (pricesIncludeTax || !_tips.Any(tip => order.TipMinor == Percent(order.SubtotalMinor - order.DiscountMinor, tip)))).ShouldBeEmpty();

        static long Percent(long minor, int percent) => (long)Math.Round(minor * percent / 100m, MidpointRounding.AwayFromZero);
    }

    [Fact]
    public async Task A_missing_base_domain_is_refused()
    {
        await using var services = SeedRows.Services(sql, DbLogin.TenantApi, [new("Volume:Orders", "10")]);

        (await Should.ThrowAsync<InvalidOperationException>(() => services.GetRequiredService<OrderVolumeSeeder>().RunAsync(Ct)))
            .Message.ShouldContain("Seed:BaseDomain");
    }

    [Fact]
    public async Task The_reports_can_be_built_from_them_and_agree()
    {
        await SeedAsync(pricesIncludeTax: false);
        await SalesRows.RefreshAsync(sql, TimeProvider.System);

        var (raw, summed) = await InVolumeAsync(async db => (
            await db.Orders.Where(order => order.PaymentStatus != PaymentStatus.Unpaid).SumAsync(order => order.TotalMinor - order.RefundedMinor, Ct),
            await db.Set<SalesDay>().SumAsync(day =>
                day.GrossMinor - day.DiscountMinor - day.RefundMinor + day.FeeMinor - day.FeeRefundMinor
                + day.TaxMinor - day.TaxRefundMinor + day.TipMinor - day.TipRefundMinor, Ct)));

        summed.ShouldBe(raw);
    }

    [Fact]
    public async Task A_database_that_has_a_restaurant_is_left_alone()
    {
        await SeedRows.SeedAsync(sql);

        await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync(pricesIncludeTax: false));

        await using var services = SeedRows.Services(sql, DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<Demo.Data.DemoDbContext>().Tenants.CountAsync(Ct)).ShouldBe(2);
    }

    private async Task<VolumeTotals> SeedAsync(bool pricesIncludeTax, int seed = 1, int orders = Orders, int days = 60)
    {
        await using var services = SeedRows.Services(sql, DbLogin.TenantApi,
        [
            new("Seed:BaseDomain", "demo.localhost"),
            new("Volume:Orders", $"{orders}"),
            new("Volume:Days", $"{days}"),
            new("Volume:RandomSeed", $"{seed}"),
            new("Volume:PricesIncludeTax", $"{pricesIncludeTax}"),
        ]);
        return (await services.GetRequiredService<OrderVolumeSeeder>().RunAsync(Ct)).ShouldNotBeNull();
    }

    private Task<VolumeTotals> StoredAsync() => InVolumeAsync(async db => new VolumeTotals(
        await db.Orders.CountAsync(Ct),
        await db.Set<OrderLine>().CountAsync(Ct),
        await db.Orders.SumAsync(order => order.TotalMinor, Ct),
        await db.Orders.SumAsync(order => order.TaxMinor, Ct),
        await db.Orders.SumAsync(order => order.RefundedMinor, Ct)));

    private async Task<T> InVolumeAsync<T>(Func<Demo.Data.DemoDbContext, Task<T>> work) =>
        await SalesRows.InTenantAsync(sql, await SeedRows.TenantIdAsync(sql, "big-data-bistro"), work);

    private async Task<int> UntrustedAsync()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT (SELECT COUNT(*) FROM sys.check_constraints WHERE is_not_trusted = 1 AND is_disabled = 0)
                 + (SELECT COUNT(*) FROM sys.foreign_keys WHERE is_not_trusted = 1 AND is_disabled = 0);
            """;
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }
}
