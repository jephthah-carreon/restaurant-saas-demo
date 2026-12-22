using Demo.Api.Errors;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Access;

/// <summary>The stores a member works in (D6.4). Any other store is one they never hear about.</summary>
internal static class MemberStores
{
    public static IQueryable<Store> StoresOf(this DemoDbContext db, MemberAccess? member)
    {
        var scope = member?.Stores ?? StoreScope.None;
        return db.Stores.Where(store => scope.AllStores || scope.StoreIds.Contains(store.Id));
    }

    public static ProblemHttpResult NotFound() => ApiProblems.For(ErrorCatalogue.NotFound, "None of your stores has this id.");
}
