using Microsoft.EntityFrameworkCore;

namespace Demo.Data;

public static class QueryableExtensions
{
    /// <summary>
    /// Reads every tenant's rows, for platform code and jobs. Archived rows stay hidden. It turns the tenant filter off
    /// for the whole query, so a tenant query must not use it in a subquery: the outer query loses its filter too.
    /// </summary>
    public static IQueryable<T> IgnoreTenantFilter<T>(this IQueryable<T> source)
        where T : class => source.IgnoreQueryFilters([QueryFilters.Tenant]);

    /// <summary>Reads archived rows too. Other tenants' rows stay hidden.</summary>
    public static IQueryable<T> IncludeArchived<T>(this IQueryable<T> source)
        where T : class => source.IgnoreQueryFilters([QueryFilters.Archived]);

    /// <summary>
    /// Reads every store's rows of the tenant, for counts that cover the whole restaurant, such as a plan limit. Other
    /// tenants' and archived rows stay hidden. Like the tenant filter, it applies to the whole query.
    /// </summary>
    public static IQueryable<T> IgnoreStoreScope<T>(this IQueryable<T> source)
        where T : class => source.IgnoreQueryFilters([QueryFilters.StoreScope]);
}
