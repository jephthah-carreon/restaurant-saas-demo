using System.Linq.Expressions;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Conventions;

internal static class TenantOwnership
{
    /// <summary>
    /// Gives every tenant-owned entity a unique key of <c>TenantId</c> plus its primary key, for composite foreign keys,
    /// unless the primary key already includes <c>TenantId</c>;
    /// a foreign key to its tenant that never cascades; <c>TenantId</c> as a concurrency token, so an update or delete
    /// matches the row only in the tenant the change names; and the <see cref="QueryFilters.Tenant"/> filter, which compares
    /// with <paramref name="currentTenantId"/>. That must read a member of the context, so each query gets its own
    /// tenant. A view has no keys and gets the filter only. Every archivable entity gets the
    /// <see cref="QueryFilters.Archived"/> filter.
    /// </summary>
    public static void Apply(ModelBuilder modelBuilder, Expression<Func<Guid>> currentTenantId)
    {
        foreach (var clrType in EntityTypes<ITenantOwned>(modelBuilder))
        {
            var entity = modelBuilder.Entity(clrType);
            if (entity.Metadata.FindPrimaryKey() is { } key)
            {
                var primaryKey = key.Properties.Select(property => property.Name).ToList();
                if (!primaryKey.Contains(nameof(ITenantOwned.TenantId)))
                {
                    entity.HasAlternateKey([nameof(ITenantOwned.TenantId), .. primaryKey]);
                }

                entity.Property(nameof(ITenantOwned.TenantId)).IsConcurrencyToken();
                entity.HasOne(typeof(Tenant)).WithMany().HasForeignKey(nameof(ITenantOwned.TenantId)).OnDelete(DeleteBehavior.NoAction);
            }

            var row = Expression.Parameter(clrType, "row");
            entity.HasQueryFilter(QueryFilters.Tenant, Expression.Lambda(
                Expression.Equal(Expression.Property(row, nameof(ITenantOwned.TenantId)), currentTenantId.Body),
                row));
        }

        foreach (var clrType in EntityTypes<IArchivable>(modelBuilder))
        {
            var row = Expression.Parameter(clrType, "row");
            modelBuilder.Entity(clrType).HasQueryFilter(QueryFilters.Archived, Expression.Lambda(
                Expression.Equal(
                    Expression.Property(row, nameof(IArchivable.ArchivedAtUtc)),
                    Expression.Constant(null, typeof(DateTime?))),
                row));
        }
    }

    private static List<Type> EntityTypes<T>(ModelBuilder modelBuilder) => modelBuilder.Model.GetEntityTypes()
        .Select(entityType => entityType.ClrType)
        .Where(typeof(T).IsAssignableFrom)
        .ToList();
}
