using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Interceptors;

/// <summary>
/// Stamps the scope's tenant on new tenant-owned rows and refuses any save that would write another tenant's row,
/// before anything is sent. A tracked row's tenant can't change: <c>TenantId</c> is part of a key, so EF refuses it.
/// <c>ExecuteUpdate</c> and <c>ExecuteDelete</c> don't come through here. The tenant filter limits which rows they touch,
/// but not what <c>ExecuteUpdate</c> sets, so it can move rows to another tenant; row-level security blocks that.
/// </summary>
public sealed class TenantStampingInterceptor : SaveChangesInterceptor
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
        if (context is not DemoDbContext db)
        {
            return;
        }

        foreach (var entry in db.ChangeTracker.Entries<ITenantOwned>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    Stamp(entry, db.ScopeTenantId);
                    break;
                case EntityState.Modified or EntityState.Deleted:
                    EnsureOwned(entry, db.ScopeTenantId);
                    break;
                default:
                    break;
            }
        }
    }

    private static void Stamp(EntityEntry<ITenantOwned> entry, Guid? scopeTenantId)
    {
        var current = Current(entry, scopeTenantId);
        var tenantId = TenantIdOf(entry);
        if (!tenantId.IsTemporary && tenantId.CurrentValue is Guid id && id != Guid.Empty && id != current)
        {
            throw Refused(entry);
        }

        tenantId.CurrentValue = current;
        tenantId.IsTemporary = false;
    }

    private static void EnsureOwned(EntityEntry<ITenantOwned> entry, Guid? scopeTenantId)
    {
        if (TenantIdOf(entry).OriginalValue is not Guid original || original != Current(entry, scopeTenantId))
        {
            throw Refused(entry);
        }
    }

    private static Guid Current(EntityEntry<ITenantOwned> entry, Guid? scopeTenantId) => scopeTenantId
        ?? throw new CrossTenantWriteException(
            $"Saving a {entry.Metadata.ClrType.Name} needs a tenant, and none is set for this scope.");

    private static PropertyEntry TenantIdOf(EntityEntry<ITenantOwned> entry) => entry.Property(nameof(ITenantOwned.TenantId));

    private static CrossTenantWriteException Refused(EntityEntry<ITenantOwned> entry) => new(
        $"A {entry.Metadata.ClrType.Name} row belongs to another tenant; a scope writes only its own tenant's rows.");
}
