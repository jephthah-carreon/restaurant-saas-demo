using Demo.Data;
using Demo.Data.Connections;
using Demo.Features.DemoRestaurants;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Seed.Volume;

/// <summary>What was written, to tell two runs apart.</summary>
public sealed record VolumeTotals(int Orders, int Lines, long TotalMinor, long TaxMinor, long RefundedMinor);

/// <summary>
/// Fills a database made for it with one restaurant and years of its orders (D13.1), for measuring the reports. A database
/// that has any other restaurant is refused, so it can never mix with the demo's own, and one that already has all the
/// orders is left as it is.
/// </summary>
public sealed partial class OrderVolumeSeeder(IServiceScopeFactory scopes, DemoSeeder demo, IOptions<VolumeOptions> options, ILogger<OrderVolumeSeeder> logger)
{
    private const int OrdersAtOnce = 5000;

    private readonly VolumeOptions _options = options.Value;

    /// <summary>Returns what was written, or nothing when the orders were there already.</summary>
    public async Task<VolumeTotals?> RunAsync(CancellationToken cancellationToken)
    {
        if (_options.Orders < 1)
        {
            throw new InvalidOperationException("Volume:Orders has to be at least 1.");
        }

        if (await IsFilledAsync(cancellationToken))
        {
            LogFilled(_options.Orders);
            return null;
        }

        var seed = VolumeRestaurant.SeedFor(_options);
        var tenantId = await demo.AddAsync(seed, cancellationToken)
            ?? throw new InvalidOperationException($"The restaurant {seed.Slug} couldn't be added.");
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var volume = new OrderVolume(_options, await RestaurantAsync(db, seed, cancellationToken));

        var totals = new VolumeTotals(0, 0, 0, 0, 0);
        var batch = new List<Order>();
        foreach (var (day, count) in volume.Days())
        {
            batch.AddRange(volume.OrdersOf(day, count));
            if (batch.Count >= OrdersAtOnce || day == _options.LastDay)
            {
                totals = Add(totals, batch);
                db.Orders.AddRange(batch);
                await AddedRows.CopyAsync(db, tenantId, batch.Count > 0 ? batch[^1].PlacedAtUtc : DateTime.UnixEpoch, cancellationToken);
                batch.Clear();
                LogProgress(totals.Orders, _options.Orders, day);
            }
        }

        LogDone(totals);
        return totals;
    }

    /// <summary>Whether the orders are there already. Anything else in the database is an error.</summary>
    private async Task<bool> IsFilledAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DatabaseLoginContext>().UsePlatform();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenants = await db.Tenants.Select(tenant => tenant.Id).ToListAsync(cancellationToken);
        if (tenants.Count == 0)
        {
            return false;
        }

        if (tenants is not [var only] || only != BigDataBistro.TenantId)
        {
            throw new InvalidOperationException("This database already has a restaurant. Make a new, migrated database for the large one.");
        }

        var orders = await db.Orders.IgnoreTenantFilter().CountAsync(cancellationToken);
        return orders == _options.Orders
            ? true
            : throw new InvalidOperationException($"This database has {orders} of {_options.Orders} orders. Drop it, and make it again.");
    }

    private static VolumeTotals Add(VolumeTotals totals, List<Order> orders) => new(
        totals.Orders + orders.Count,
        totals.Lines + orders.Sum(order => order.Lines.Count),
        totals.TotalMinor + orders.Sum(order => order.TotalMinor),
        totals.TaxMinor + orders.Sum(order => order.TaxMinor),
        totals.RefundedMinor + orders.Sum(order => order.RefundedMinor));

    private static async Task<VolumeRestaurant> RestaurantAsync(DemoDbContext db, SeedTenant seed, CancellationToken cancellationToken)
    {
        var stores = await db.Stores.AsNoTracking().ToListAsync(cancellationToken);
        var taxes = await db.TaxComponents.AsNoTracking().ToListAsync(cancellationToken);
        var kinds = await db.TaxCategories.AsNoTracking().ToDictionaryAsync(category => category.Id, category => category.Kind, cancellationToken);
        var items = await db.MenuItems.AsNoTracking().Where(item => item.Kind == MenuItemKind.Standard).ToListAsync(cancellationToken);
        return new(
            seed.Currency,
            seed.Market.PricesIncludeTax(),
            await db.Menus.Select(menu => menu.Id).FirstAsync(cancellationToken),
            await db.PromoCodes.AsNoTracking().SingleAsync(cancellationToken),
            [
                .. seed.Stores.Select(like =>
                {
                    var store = stores.Single(row => row.Slug == like.Slug);
                    return new VolumeStore(store.Id, store.TimeZone, like.Hours, [.. taxes.Where(tax => tax.StoreId == store.Id)]);
                }),
            ],
            // By name, since the ids differ each time.
            [.. items.OrderBy(item => item.Name, StringComparer.Ordinal).Select(item => new VolumeItem(item.Id, item.Name, Money.Round(item.BasePrice, seed.Currency).Minor, kinds[item.TaxCategoryId]))]);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Orders} of {All} orders written, up to {Day}")]
    private partial void LogProgress(int orders, int all, DateOnly day);

    [LoggerMessage(Level = LogLevel.Information, Message = "The database already has all {Orders} orders")]
    private partial void LogFilled(int orders);

    [LoggerMessage(Level = LogLevel.Information, Message = "The large restaurant is ready: {Totals}")]
    private partial void LogDone(VolumeTotals totals);
}
