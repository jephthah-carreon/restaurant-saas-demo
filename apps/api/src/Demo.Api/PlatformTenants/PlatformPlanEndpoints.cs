using System.ComponentModel.DataAnnotations;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.PlatformAuth;
using Demo.Data;
using Demo.Data.Tenancy;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformTenants;

/// <summary>
/// A tenant's plan and feature switches (D1.2g). Both are on the tenant's row, so they share its version. The demo's
/// shared tenants keep theirs, and demo admins only look.
/// </summary>
internal static class PlatformPlanEndpoints
{
    public static void Map(RouteGroupBuilder platform)
    {
        platform.MapGet("/plans", ListAsync)
            .WithTags("Plans")
            .RequirePlatformStaff()
            .WithSummary("The plans")
            .WithDescription("Every plan and its limits, smallest first.");

        var plan = platform.MapGroup("/tenants/{tenantId:guid}/plan")
            .WithTags("Plans")
            .RequirePlatformStaff();
        plan.MapGet("/", GetAsync)
            .WithSummary("A tenant's plan, use and features")
            .WithDescription("How much of each limit the tenant uses, and which features are on. The ETag is the tenant's version.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
        plan.MapPut("/", UpdateAsync)
            .WithSummary("Change a tenant's plan and features")
            .WithDescription("Needs If-Match with the tenant's ETag. A plan smaller than the tenant's use removes nothing; it refuses "
                + "additions until there is room. Not for shared demo restaurants.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Ok<PlanListResponse>> ListAsync(DemoDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(new PlanListResponse(await db.Plans.AsNoTracking()
            .OrderBy(plan => plan.SortOrder)
            .Select(plan => new PlanResponse(plan.Key, plan.Name, plan.MaxStores, plan.MaxStaff, plan.MaxDevices))
            .ToListAsync(cancellationToken)));

    private static async Task<Results<Ok<TenantPlanResponse>, ProblemHttpResult>> GetAsync(
        Guid tenantId, DemoDbContext db, TimeProvider time, HttpContext context, CancellationToken cancellationToken) =>
        await FindTenantAsync(db, tenantId, cancellationToken) is { } tenant
            ? await RespondAsync(db, tenant, time, context, cancellationToken)
            : NoTenant();

    private static async Task<Results<Ok<TenantPlanResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid tenantId,
        UpdateTenantPlanRequest request,
        DemoDbContext db,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can look at plans and features but not change them.");
        }

        if (await FindTenantAsync(db, tenantId, cancellationToken) is not { } tenant)
        {
            return NoTenant();
        }

        if (tenant.IsSeeded)
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "This is one of the demo's shared restaurants, so its plan and features can't change.");
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the tenant's ETag in If-Match.");
        }

        if (kind == IfMatchKind.Unmatched || !version.AsSpan().SequenceEqual(tenant.RowVersion))
        {
            return PreconditionFailed();
        }

        var errors = new Dictionary<string, string[]>();
        var planKeys = await db.Plans.Select(plan => plan.Key).ToListAsync(cancellationToken);
        if (!planKeys.Contains(request.Plan, StringComparer.Ordinal))
        {
            errors[nameof(request.Plan)] = ["Choose one of the plans."];
        }

        if (request.Features.Except(TenantFeatures.All, StringComparer.Ordinal).Any())
        {
            errors[nameof(request.Features)] = [$"Choose from {string.Join(", ", TenantFeatures.All)}."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var changes = new Dictionary<string, object>();
        if (tenant.PlanKey != request.Plan)
        {
            changes["plan"] = new { From = tenant.PlanKey, To = request.Plan };
            tenant.PlanKey = request.Plan;
        }

        var before = TenantFeatures.Except(tenant.DisabledFeatures);
        var disabled = TenantFeatures.Except(request.Features);
        var after = TenantFeatures.Except(disabled);
        if (!before.SequenceEqual(after, StringComparer.Ordinal))
        {
            changes["features"] = new { From = before, To = after };
            tenant.DisabledFeatures = [.. disabled];
        }

        if (changes.Count > 0)
        {
            audit.Record(new AuditIntent("tenant.plan_updated", nameof(Tenant), tenant.Id.ToString("D"), Details: new { Changes = changes }));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return PreconditionFailed();
            }
        }

        return await RespondAsync(db, tenant, time, context, cancellationToken);
    }

    private static Task<Tenant?> FindTenantAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.Tenants.AsTracking().SingleOrDefaultAsync(tenant => tenant.Id == tenantId && tenant.Status != TenantStatus.Deleted, cancellationToken);

    private static async Task<Ok<TenantPlanResponse>> RespondAsync(
        DemoDbContext db, Tenant tenant, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        var plan = await db.Plans.AsNoTracking().SingleAsync(row => row.Key == tenant.PlanKey, cancellationToken);
        var stores = await db.Stores.IgnoreTenantFilter()
            .CountAsync(store => store.TenantId == tenant.Id && store.Status == StoreStatus.Active, cancellationToken);
        var staff = await PlanLimits.Staff(db, time.GetUtcNow().UtcDateTime).IgnoreTenantFilter()
            .CountAsync(member => member.TenantId == tenant.Id, cancellationToken);
        var devices = await db.Devices.IgnoreTenantFilter()
            .CountAsync(device => device.TenantId == tenant.Id && device.Status != DeviceStatus.Disabled, cancellationToken);
        var etag = ETags.For(tenant.RowVersion);
        context.Response.Headers.ETag = etag;
        return TypedResults.Ok(new TenantPlanResponse(
            new PlanResponse(plan.Key, plan.Name, plan.MaxStores, plan.MaxStaff, plan.MaxDevices),
            stores,
            staff,
            devices,
            [.. TenantFeatures.All.Select(feature => new FeatureResponse(feature, !tenant.DisabledFeatures.Contains(feature)))],
            etag));
    }

    private static ProblemHttpResult NoTenant() => ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.");

    private static ProblemHttpResult PreconditionFailed() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The tenant changed since you opened it. Reload it and try again.");
}

/// <summary>The plans, smallest first.</summary>
public sealed record PlanListResponse(IReadOnlyList<PlanResponse> Plans);

/// <summary>A plan and its limits.</summary>
/// <param name="Key">The plan's key, such as <c>standard</c>.</param>
/// <param name="Name">The plan's name.</param>
/// <param name="MaxStores">How many active stores it allows.</param>
/// <param name="MaxStaff">How many people it allows, open invites included.</param>
/// <param name="MaxDevices">How many devices it allows.</param>
public sealed record PlanResponse(string Key, string Name, int MaxStores, int MaxStaff, int MaxDevices);

/// <summary>A tenant's plan, what it uses and its features.</summary>
/// <param name="Plan">The plan and its limits.</param>
/// <param name="Stores">How many active stores the tenant has.</param>
/// <param name="Staff">How many people it has, open invites included.</param>
/// <param name="Devices">How many of its devices aren't disabled.</param>
/// <param name="Features">Every feature and whether it is on.</param>
/// <param name="Etag">The tenant's version, for If-Match.</param>
public sealed record TenantPlanResponse(PlanResponse Plan, int Stores, int Staff, int Devices, IReadOnlyList<FeatureResponse> Features, string Etag);

/// <summary>A feature and whether the tenant has it.</summary>
/// <param name="Key">The feature's key, such as <c>devices</c>.</param>
/// <param name="Enabled">Whether it is on.</param>
public sealed record FeatureResponse(string Key, bool Enabled);

/// <summary>A tenant's new plan and features; send both.</summary>
public sealed record UpdateTenantPlanRequest
{
    /// <summary>The plan's key.</summary>
    [Required]
    [MaxLength(32)]
    public required string Plan { get; init; }

    /// <summary>The features to leave on; every other one is switched off.</summary>
    [Required]
    [MaxLength(50)]
    public required IReadOnlyList<string> Features { get; init; }
}
