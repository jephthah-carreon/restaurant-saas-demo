using System.Linq.Expressions;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Conventions;

internal static class StoreOwnership
{
    /// <summary>
    /// Gives <see cref="Store"/> (by its <c>Id</c>) and every <see cref="IStoreOwned"/> entity (by its <c>StoreId</c>) the
    /// <see cref="QueryFilters.StoreScope"/> filter: all rows when the scope covers every store, otherwise only rows of the
    /// listed stores. <paramref name="allStores"/> and <paramref name="storeIds"/> must read members of the context, so
    /// each query gets its own scope.
    /// </summary>
    public static void Apply(ModelBuilder modelBuilder, Expression<Func<bool>> allStores, Expression<Func<IReadOnlyCollection<Guid>>> storeIds)
    {
        AddFilter(modelBuilder, typeof(Store), nameof(Store.Id), allStores, storeIds);
        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(entity => entity.ClrType).Where(typeof(IStoreOwned).IsAssignableFrom))
        {
            AddFilter(modelBuilder, clrType, nameof(IStoreOwned.StoreId), allStores, storeIds);
        }
    }

    private static void AddFilter(
        ModelBuilder modelBuilder,
        Type clrType,
        string storeIdProperty,
        Expression<Func<bool>> allStores,
        Expression<Func<IReadOnlyCollection<Guid>>> storeIds)
    {
        var row = Expression.Parameter(clrType, "row");
        var contains = Expression.Call(
            typeof(Enumerable), nameof(Enumerable.Contains), [typeof(Guid)], storeIds.Body, Expression.Property(row, storeIdProperty));
        modelBuilder.Entity(clrType).HasQueryFilter(
            QueryFilters.StoreScope, Expression.Lambda(Expression.OrElse(allStores.Body, contains), row));
    }
}
