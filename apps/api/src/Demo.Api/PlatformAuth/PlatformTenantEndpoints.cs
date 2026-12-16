using Demo.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformAuth;

/// <summary>Tenants as platform staff see them, across every tenant (D6.5).</summary>
internal static class PlatformTenantEndpoints
{
    public static void Map(RouteGroupBuilder platform)
    {
        platform.MapGet("/tenants", ListAsync)
            .WithTags("Tenants")
            .RequirePlatformStaff()
            .WithSummary("List every tenant")
            .WithDescription("Each tenant with its status and how many stores it has, by name. Reads across tenants as the platform database login.");
    }

    private static async Task<Ok<TenantListResponse>> ListAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        var tenants = await db.Tenants
            .OrderBy(tenant => tenant.Name)
            .ThenBy(tenant => tenant.Id)
            .Select(tenant => new TenantSummaryResponse(
                tenant.Id,
                tenant.Slug,
                tenant.Name,
                tenant.Status,
                db.Stores.IgnoreTenantFilter().Count(store => store.TenantId == tenant.Id)))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new TenantListResponse(tenants));
    }
}

/// <summary>Every tenant, by name.</summary>
/// <param name="Tenants">The tenants.</param>
public sealed record TenantListResponse(IReadOnlyList<TenantSummaryResponse> Tenants);

/// <summary>One tenant as platform staff see it.</summary>
/// <param name="Id">The tenant's id.</param>
/// <param name="Slug">The tenant's slug, its host label.</param>
/// <param name="Name">The restaurant's name.</param>
/// <param name="Status">Whether the tenant is active.</param>
/// <param name="StoreCount">How many stores it has, archived ones not counted.</param>
public sealed record TenantSummaryResponse(Guid Id, string Slug, string Name, TenantStatus Status, int StoreCount);
