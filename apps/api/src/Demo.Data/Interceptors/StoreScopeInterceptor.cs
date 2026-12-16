using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Interceptors;

/// <summary>
/// Refuses any save that would add, change or delete a store's row outside the scope's stores, before anything is sent
/// (D6.4). The store scope filter already hides those rows; this catches a row reached around it. Adding, archiving or
/// deleting a store needs every store: it changes the whole restaurant. <c>ExecuteUpdate</c> and <c>ExecuteDelete</c> don't come through here; the filter limits which rows they
/// touch.
/// </summary>
public sealed class StoreScopeInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Check(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Check(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Check(DbContext? context)
    {
        if (context is not DemoDbContext db || db.StoreScope.AllStores)
        {
            return;
        }

        var scope = db.StoreScope;
        foreach (var entry in db.ChangeTracker.Entries().Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            switch (entry.Entity)
            {
                case Store when entry.State is EntityState.Added or EntityState.Deleted
                    || entry.Property(nameof(Store.ArchivedAtUtc)).IsModified:
                    throw new StoreScopeWriteException("Adding, archiving or deleting a store needs access to every store.");
                case Store:
                    EnsureInScope(entry, nameof(Store.Id), scope);
                    break;
                case IStoreOwned:
                    EnsureInScope(entry, nameof(IStoreOwned.StoreId), scope);
                    break;
                default:
                    break;
            }
        }
    }

    private static void EnsureInScope(EntityEntry entry, string storeIdProperty, StoreScope scope)
    {
        var storeId = entry.Property(storeIdProperty);
        var touched = entry.State == EntityState.Added ? [storeId.CurrentValue] : new[] { storeId.OriginalValue, storeId.CurrentValue };
        if (touched.Any(id => id is not Guid store || !scope.StoreIds.Contains(store)))
        {
            throw new StoreScopeWriteException(
                $"A {entry.Metadata.ClrType.Name} row belongs to a store outside this scope; a scope writes only its own stores' rows.");
        }
    }
}
