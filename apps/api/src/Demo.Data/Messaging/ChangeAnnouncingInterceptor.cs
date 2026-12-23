using Demo.Platform.Access;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Messaging;

/// <summary>
/// Announces what a save changes that open pages show, in the same transaction (D11.1), so no code that changes it has to
/// remember to: every order, and what a customer sees of a store. The restaurant's own name and currency are left to the page's
/// regular refresh: only the platform changes them.
/// </summary>
public sealed class ChangeAnnouncingInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Announce(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Announce(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Announce(DbContext? context)
    {
        if (context is not DemoDbContext db)
        {
            return;
        }

        var changed = db.ChangeTracker.Entries<ITenantOwned>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        db.OutboxMessages.AddRange(changed
            .Where(entry => entry.State != EntityState.Deleted)
            .Select(entry => entry.Entity)
            .OfType<Order>()
            .Select(order => Outbox.Message(new OrderChanged(order.Id), order.TenantId, now)));
        db.OutboxMessages.AddRange(changed
            .Where(IsOnMenu)
            .GroupBy(entry => entry.Entity.TenantId, entry => new MenuChanged(StoreOf(entry.Entity), entry.Entity is Store or StoreOpeningPeriod))
            .SelectMany(tenant => Merge([.. tenant]).Select(message => Outbox.Message(message, tenant.Key, now))));
    }

    /// <summary>One message for the whole restaurant, or else one for each store.</summary>
    private static IEnumerable<MenuChanged> Merge(List<MenuChanged> changes) =>
        changes.Exists(change => change.StoreId is null)
            ? [new(null, changes.Exists(change => change.InStoreList))]
            : changes.GroupBy(change => change.StoreId).Select(store => new MenuChanged(store.Key, store.Any(change => change.InStoreList)));

    /// <summary>Whether a customer's page shows it, or something worked out from it.</summary>
    private static bool IsOnMenu(EntityEntry<ITenantOwned> entry) => entry.Entity is
        Menu or Category or CategoryItem or MenuItem or MenuItemModifierGroup or ModifierGroup or ModifierOption or TaxCategory
        or Store or StoreMenuItem or StoreModifierOption or StoreSoldOut or StoreOpeningPeriod or StoreOrderingSettings
        or StorePaymentSettings or TaxProfile or TaxComponent;

    /// <summary>The one store it is about; <see langword="null"/> when it is the whole restaurant's.</summary>
    private static Guid? StoreOf(ITenantOwned row) => row switch
    {
        Store store => store.Id,
        IStoreOwned owned => owned.StoreId,
        _ => null,
    };
}
