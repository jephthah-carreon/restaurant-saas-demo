using Demo.Api.Errors;
using Demo.Data;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Storefront;

/// <summary>The stores customers can see.</summary>
internal static class StorefrontStores
{
    public static IQueryable<Store> SellingStores(this DemoDbContext db) => db.Stores.AsNoTracking().Where(store => store.Status == StoreStatus.Active);

    public static ProblemHttpResult NotFound() => ApiProblems.For(ErrorCatalogue.NotFound, "The restaurant has no store at this address.");
}
