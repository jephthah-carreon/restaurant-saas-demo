using Demo.Api.Devices;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.PlatformAuth;
using Demo.Api.PlatformUsers;
using Demo.Data;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformTenants;

/// <summary>
/// A tenant's POS terminals and kiosks for platform staff (D1.12d): they see each one and can disable any of them. The
/// write runs on the tenant login, so it is an entry on the tenant's chain. The demo's shared tenants keep their
/// devices, and demo admins only look.
/// </summary>
internal static class PlatformDeviceEndpoints
{
    public static void Map(RouteGroupBuilder platform)
    {
        var devices = platform.MapGroup("/tenants/{tenantId:guid}/devices")
            .WithTags("Devices")
            .RequirePlatformStaff();

        devices.MapGet("/", ListAsync)
            .WithSummary("A tenant's devices")
            .WithDescription("Every POS terminal and kiosk, by store and name.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        devices.MapPost("/{deviceId:guid}/disable", DisableAsync)
            .WithSummary("Disable a tenant's device")
            .WithDescription("The device stops working and no longer counts against the plan; the restaurant can pair it again. Disabling a disabled device changes nothing. Not for shared demo restaurants.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<PlatformDeviceListResponse>, ProblemHttpResult>> ListAsync(
        Guid tenantId, DemoDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await FindTenantAsync(db, tenantId, cancellationToken) is null)
        {
            return NoTenant();
        }

        var now = time.GetUtcNow().UtcDateTime;
        var rows = await db.Devices.IgnoreTenantFilter().AsNoTracking()
            .Where(device => device.TenantId == tenantId)
            .Join(
                db.Stores.IgnoreTenantFilter().IncludeArchived(),
                device => new { device.TenantId, device.StoreId },
                store => new { store.TenantId, StoreId = store.Id },
                (device, store) => new { Device = device, StoreName = store.Name, StoreArchived = store.ArchivedAtUtc != null })
            .OrderBy(row => row.StoreName)
            .ThenBy(row => row.Device.Name)
            .ThenBy(row => row.Device.Id)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new PlatformDeviceListResponse([.. rows.Select(row => DeviceResponse.From(row.Device, row.StoreName, now, row.StoreArchived))]));
    }

    private static async Task<Results<Ok<DeviceResponse>, ProblemHttpResult>> DisableAsync(
        Guid tenantId,
        Guid deviceId,
        DemoDbContext db,
        TenantLoginScopes scopes,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can look at devices but not change them.");
        }

        switch (await FindTenantAsync(db, tenantId, cancellationToken))
        {
            case null:
                return NoTenant();
            case { IsSeeded: true }:
                return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "This is one of the demo's shared restaurants, so its devices can't change.");
        }

        var result = await scopes.RunAsync<(ProblemHttpResult? Problem, DeviceResponse? Device)>(tenantId, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            var row = await tenantDb.Devices.AsTracking()
                .Where(device => device.Id == deviceId)
                .Join(tenantDb.Stores.IncludeArchived(), device => device.StoreId, store => store.Id, (device, store) => new { Device = device, StoreName = store.Name, StoreArchived = store.ArchivedAtUtc != null })
                .SingleOrDefaultAsync(cancellationToken);
            if (row is null)
            {
                return (ApiProblems.For(ErrorCatalogue.NotFound, "This tenant has no such device."), null);
            }

            if (row.Device.Status != DeviceStatus.Disabled)
            {
                row.Device.Disable();
                services.GetRequiredService<IAuditWriter>().Record(new AuditIntent("device.disabled", nameof(Device), row.Device.Id.ToString("D")));
                try
                {
                    await tenantDb.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    return (ApiProblems.For(ErrorCatalogue.Conflict, "The device changed at the same moment. Refresh and try again."), null);
                }
            }

            return (null, DeviceResponse.From(row.Device, row.StoreName, time.GetUtcNow().UtcDateTime, row.StoreArchived));
        });
        if (result.Problem is not null)
        {
            return result.Problem;
        }

        context.Response.Headers.ETag = result.Device!.Etag;
        return TypedResults.Ok(result.Device);
    }

    private static Task<Tenant?> FindTenantAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.Tenants.SingleOrDefaultAsync(tenant => tenant.Id == tenantId && tenant.Status != TenantStatus.Deleted, cancellationToken);

    private static ProblemHttpResult NoTenant() => ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.");
}

/// <summary>A tenant's devices.</summary>
/// <param name="Devices">Every POS terminal and kiosk, by store and name.</param>
public sealed record PlatformDeviceListResponse(IReadOnlyList<DeviceResponse> Devices);
