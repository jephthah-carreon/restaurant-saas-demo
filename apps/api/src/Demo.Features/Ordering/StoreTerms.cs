using Demo.Data;
using Demo.Features.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Ordering;

/// <summary>Everything a store's prices follow from at one moment.</summary>
/// <param name="Menu">What it sells.</param>
/// <param name="Ordering">Which orders it takes.</param>
/// <param name="Payments">Its delivery fee and tips.</param>
/// <param name="Surcharge">Its surcharge today, on its own calendar; null when none applies.</param>
/// <param name="TaxKinds">The kind of each of the restaurant's tax categories.</param>
/// <param name="Taxes">The taxes in force on the store's calendar.</param>
/// <param name="TaxProfile">What the store's receipts say; null until it has tax settings.</param>
/// <param name="PricesIncludeTax">Whether its prices already hold the tax.</param>
/// <param name="Currency">The restaurant's currency.</param>
public sealed record StoreTerms(
    ResolvedMenu Menu,
    StoreOrderingSettings Ordering,
    StorePaymentSettings Payments,
    StoreSurcharge? Surcharge,
    IReadOnlyDictionary<Guid, TaxCategoryKind> TaxKinds,
    IReadOnlyList<TaxComponent> Taxes,
    TaxProfile? TaxProfile,
    bool PricesIncludeTax,
    string Currency)
{
    /// <summary>Whether customers can enter a promo code: the restaurant's plan has them, and it has some.</summary>
    public bool TakesPromoCodes { get; init; }
}

/// <summary>Reads a store's terms.</summary>
public sealed class StoreTermsReader(DemoDbContext db, MenuResolver menus)
{
    public async Task<StoreTerms> ReadAsync(Store store, MenuChannel channel, DateTime utc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        var today = store.DateAt(utc);
        var restaurant = await db.Tenants.Where(tenant => tenant.Id == store.TenantId)
            .Select(tenant => new
            {
                tenant.Currency,
                TakesPromoCodes = !tenant.DisabledFeatures.Contains(TenantFeatures.PromoCodes) && db.PromoCodes.Any(),
            })
            .SingleAsync(cancellationToken);
        var payments = await db.StorePaymentSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == store.Id, cancellationToken)
            ?? StorePaymentSettings.Default(store.Id);
        return new(
            await menus.ResolveAsync(store, restaurant.Currency, channel, utc, cancellationToken),
            await db.StoreOrderingSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == store.Id, cancellationToken)
                ?? StoreOrderingSettings.Default(store.Id),
            payments,
            payments.SurchargeOn(today),
            await db.TaxCategories.AsNoTracking().ToDictionaryAsync(category => category.Id, category => category.Kind, cancellationToken),
            TaxComponent.InForce(await db.TaxComponents.AsNoTracking().Where(row => row.StoreId == store.Id).ToListAsync(cancellationToken), today),
            await db.TaxProfiles.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == store.Id, cancellationToken),
            store.TaxMarket.PricesIncludeTax(),
            restaurant.Currency)
        {
            TakesPromoCodes = restaurant.TakesPromoCodes,
        };
    }
}
