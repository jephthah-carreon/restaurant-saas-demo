using Demo.Api.Errors;
using Demo.Api.VisitorRestaurants;
using Demo.Data;
using Demo.Data.Connections;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformTenants;

/// <summary>
/// On the admin host, refuses a change to a tenant whose data is in a database of its own: the admin app reads and
/// writes the main one (D6.2), so the change would be nowhere the tenant sees it. What the catalog decides, such as
/// suspending, is marked with <see cref="WorksFromCatalog"/> and goes on.
/// </summary>
internal sealed class OwnDatabaseFilter(DemoDbContext db) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        return !HttpMethods.IsGet(http.Request.Method)
            && http.GetEndpoint()?.Metadata.GetMetadata<WorksFromCatalog>() is null
            && VisitorRestaurantFilter.TenantIdOf(http) is { } tenantId
            && await HasOwnDatabaseAsync(db, tenantId, http.RequestAborted)
            ? Refusal()
            : await next(context);
    }

    public static Task<bool> HasOwnDatabaseAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.TenantPlacements.AnyAsync(placement => placement.TenantId == tenantId && placement.DatabaseKey != DatabaseKeys.Main, cancellationToken);

    public static ProblemHttpResult Refusal() => ApiProblems.For(
        ErrorCatalogue.OwnDatabase, "This restaurant's data is in a database of its own, which the admin app can't open or change.");
}

/// <summary>Endpoint metadata: the change is to the catalog in the main database, so it works for every tenant.</summary>
internal sealed record WorksFromCatalog;
