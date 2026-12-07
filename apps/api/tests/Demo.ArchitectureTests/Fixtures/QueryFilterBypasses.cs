using Microsoft.EntityFrameworkCore;

namespace Demo.ArchitectureTests.Fixtures;

/// <summary>Queries that turn off every filter, for the query filter rule to find.</summary>
internal static class QueryFilterBypasses
{
    public static IQueryable<T> Direct<T>(IQueryable<T> source)
        where T : class => source.IgnoreQueryFilters();

    public static Func<IQueryable<T>, IQueryable<T>> InALambda<T>()
        where T : class => source => source.IgnoreQueryFilters();

    public static IQueryable<T> InASubquery<T>(IQueryable<T> source)
        where T : class => source.Where(row => source.IgnoreQueryFilters().Any());
}

/// <summary>A query that turns off one filter by name, which the rule allows.</summary>
internal static class NamedQueryFilterUses
{
    public static IQueryable<T> OneFilterOff<T>(IQueryable<T> source)
        where T : class => source.IgnoreQueryFilters(["Tenant"]);
}
