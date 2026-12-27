using Demo.Data;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Ordering;

public static class StoreOrdering
{
    /// <summary>Which orders a store takes now: its own settings, without what the restaurant's plan has switched off.</summary>
    public static async Task<StoreOrderingSettings> OrderingOfAsync(this DemoDbContext db, Store store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(store);
        var settings = await db.StoreOrderingSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == store.Id, cancellationToken)
            ?? StoreOrderingSettings.Default(store.Id);
        settings.WebDelivery = settings.WebDelivery
            && !await db.Tenants.AnyAsync(tenant => tenant.Id == store.TenantId && tenant.DisabledFeatures.Contains(TenantFeatures.Delivery), cancellationToken);
        return settings;
    }
}
