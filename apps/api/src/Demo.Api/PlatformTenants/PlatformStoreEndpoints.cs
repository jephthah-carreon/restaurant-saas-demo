using System.ComponentModel.DataAnnotations;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.PlatformAuth;
using Demo.Api.PlatformUsers;
using Demo.Data;
using Demo.Data.Menus;
using Demo.Data.Tenancy;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformTenants;

/// <summary>
/// A tenant's stores at account level (D1.2g): platform staff add one, set its time zone and tax market, and deactivate
/// or reactivate it. Writes run on the tenant login, so they are entries on the tenant's chain. The demo's shared
/// tenants keep their stores, and demo admins only look.
/// </summary>
internal static class PlatformStoreEndpoints
{
    private const int MaxAttempts = 3;

    public static void Map(RouteGroupBuilder platform)
    {
        var stores = platform.MapGroup("/tenants/{tenantId:guid}/stores")
            .WithTags("Stores")
            .RequirePlatformStaff();

        stores.MapGet("/", ListAsync)
            .WithSummary("A tenant's stores")
            .WithDescription("Every store that isn't archived, by name, inactive ones included. Each etag is the version to send in If-Match when changing that store.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        stores.MapPost("/", AddAsync)
            .WithSummary("Add a store")
            .WithDescription("The slug is the store's path on the tenant's host and can't change later. Refused when the plan has no room for another active store. Not for shared demo restaurants.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        stores.MapPut("/{storeId:guid}", UpdateAsync)
            .WithSummary("Change a store's time zone or tax market")
            .WithDescription("Needs If-Match with the store's ETag. Sales count under the new time zone from the next trading day. Not for shared demo restaurants.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        stores.MapPost("/{storeId:guid}/deactivate", DeactivateAsync)
            .WithSummary("Deactivate a store")
            .WithDescription("The store stops taking orders and keeps its data and slug. Deactivating an inactive store changes nothing.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        stores.MapPost("/{storeId:guid}/reactivate", ReactivateAsync)
            .WithSummary("Reactivate a store")
            .WithDescription("The store can take orders again. Refused when the plan has no room for another active store. Reactivating an active store changes nothing.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<StoreListResponse>, ProblemHttpResult>> ListAsync(
        Guid tenantId, DemoDbContext db, CancellationToken cancellationToken)
    {
        if (await FindTenantAsync(db, tenantId, cancellationToken) is null)
        {
            return NoTenant();
        }

        var stores = await db.Stores.IgnoreTenantFilter().AsNoTracking()
            .Where(store => store.TenantId == tenantId)
            .OrderBy(store => store.Name)
            .ThenBy(store => store.Id)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new StoreListResponse([.. stores.Select(ToResponse)]));
    }

    private static async Task<Results<Created<StoreResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        Guid tenantId,
        AddStoreRequest request,
        DemoDbContext db,
        TenantLoginScopes scopes,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await RefusalAsync(db, tenantId, context, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var slug = request.Slug.Trim();
        var name = request.Name.Trim();
        var errors = Problems(request.TimeZone, request.TaxMarket, await CurrencyAsync(db, tenantId, cancellationToken));
        if (StoreRules.SlugProblems(slug) is { Count: > 0 } slugProblems)
        {
            errors[nameof(AddStoreRequest.Slug)] = [.. slugProblems];
        }

        if (name.Length is 0 or > TenantRules.NameMaxLength)
        {
            errors[nameof(AddStoreRequest.Name)] = [$"Enter a name of up to {TenantRules.NameMaxLength} characters."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var store = new Store { Id = SequentialIds.New(), Slug = slug, Name = name, TimeZone = request.TimeZone, TaxMarket = request.TaxMarket };
        var refused = await scopes.RunAsync<ProblemHttpResult?>(tenantId, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            await using var transaction = await tenantDb.Database.BeginTransactionAsync(cancellationToken);
            await tenantDb.LockUntilCommitAsync(TenantMenus.LockName(tenantId), cancellationToken);
            if (Problems(request.TimeZone, request.TaxMarket, await CurrencyAsync(tenantDb, tenantId, cancellationToken)).Count > 0)
            {
                return ApiProblems.For(ErrorCatalogue.Conflict, "The restaurant's currency just changed. Reload the page and choose the store's tax market again.");
            }

            if (await FullAsync(services, cancellationToken) is { } full)
            {
                return full;
            }

            tenantDb.Stores.Add(store);
            try
            {
                await tenantDb.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
            {
                return ApiProblems.For(ErrorCatalogue.StoreSlugTaken, $"This restaurant already has, or had, a store at /{slug}.");
            }
        });
        if (refused is not null)
        {
            return refused;
        }

        var response = ToResponse(store);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/platform/tenants/{tenantId}/stores", response);
    }

    private static async Task<Results<Ok<StoreResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid tenantId,
        Guid storeId,
        UpdateStoreRequest request,
        DemoDbContext db,
        TenantLoginScopes scopes,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await RefusalAsync(db, tenantId, context, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the store's ETag in If-Match.");
        }

        var errors = Problems(request.TimeZone, request.TaxMarket, await CurrencyAsync(db, tenantId, cancellationToken));
        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var (problem, store) = await ChangeAsync(
            scopes,
            tenantId,
            storeId,
            action: null,
            row =>
            {
                row.SetTradingDay(request.TimeZone, row.CloseoutHour, time.GetUtcNow().UtcDateTime);
                row.TaxMarket = request.TaxMarket;
            },
            (row, _) => Task.FromResult(
                kind == IfMatchKind.Version && version.AsSpan().SequenceEqual(row.RowVersion) ? null : PreconditionFailed()),
            cancellationToken);
        return problem is null ? Respond(context, store!) : problem;
    }

    private static Task<Results<Ok<StoreResponse>, ProblemHttpResult>> DeactivateAsync(
        Guid tenantId, Guid storeId, DemoDbContext db, TenantLoginScopes scopes, HttpContext context, CancellationToken cancellationToken) =>
        SetStatusAsync(tenantId, storeId, StoreStatus.Inactive, "store.deactivated", db, scopes, context, cancellationToken);

    private static Task<Results<Ok<StoreResponse>, ProblemHttpResult>> ReactivateAsync(
        Guid tenantId, Guid storeId, DemoDbContext db, TenantLoginScopes scopes, HttpContext context, CancellationToken cancellationToken) =>
        SetStatusAsync(tenantId, storeId, StoreStatus.Active, "store.reactivated", db, scopes, context, cancellationToken);

    private static async Task<Results<Ok<StoreResponse>, ProblemHttpResult>> SetStatusAsync(
        Guid tenantId,
        Guid storeId,
        StoreStatus status,
        string action,
        DemoDbContext db,
        TenantLoginScopes scopes,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await RefusalAsync(db, tenantId, context, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var (problem, store) = await ChangeAsync(
            scopes,
            tenantId,
            storeId,
            action,
            row => row.Status = status,
            (row, services) => status == StoreStatus.Active ? ReactivationRefusalAsync(row, services, cancellationToken) : Task.FromResult<ProblemHttpResult?>(null),
            cancellationToken);
        return problem is null ? Respond(context, store!) : problem;
    }

    private static async Task<ProblemHttpResult?> ReactivationRefusalAsync(Store store, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (store.Status == StoreStatus.Active || await FullAsync(services, cancellationToken) is not { } full)
        {
            return null;
        }

        // Someone may have reactivated this very store while this request waited for the limit's lock.
        await services.GetRequiredService<DemoDbContext>().Entry(store).ReloadAsync(cancellationToken);
        return store.Status == StoreStatus.Active ? null : full;
    }

    /// <summary>
    /// Changes one store on the tenant login; a change that leaves it as it was saves nothing. An action names the change
    /// beside the row's own audit entry. When someone saved first, it looks again, so the same change twice is no conflict.
    /// </summary>
    private static Task<(ProblemHttpResult? Problem, Store? Store)> ChangeAsync(
        TenantLoginScopes scopes,
        Guid tenantId,
        Guid storeId,
        string? action,
        Action<Store> change,
        Func<Store, IServiceProvider, Task<ProblemHttpResult?>> refuse,
        CancellationToken cancellationToken) =>
        scopes.RunAsync<(ProblemHttpResult?, Store?)>(tenantId, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                await using var transaction = await tenantDb.Database.BeginTransactionAsync(cancellationToken);
                if (await tenantDb.Stores.AsTracking().SingleOrDefaultAsync(row => row.Id == storeId, cancellationToken) is not { } store)
                {
                    return (ApiProblems.For(ErrorCatalogue.NotFound, "This tenant has no such store."), null);
                }

                if (await refuse(store, services) is { } refused)
                {
                    return (refused, null);
                }

                change(store);
                if (!tenantDb.ChangeTracker.HasChanges())
                {
                    return (null, store);
                }

                if (action is not null)
                {
                    services.GetRequiredService<IAuditWriter>().Record(new AuditIntent(action, nameof(Store), store.Id.ToString("D")));
                }

                try
                {
                    await tenantDb.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return (null, store);
                }
                catch (DbUpdateConcurrencyException)
                {
                    tenantDb.ChangeTracker.Clear();
                }
            }

            return (ApiProblems.For(ErrorCatalogue.Conflict, "This store changed at the same moment. Refresh and try again."), null);
        });

    private static async Task<ProblemHttpResult?> FullAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<PlanLimits>().FullAsync(PlanLimit.Stores, cancellationToken) is { } full
            ? ApiProblems.For(
                ErrorCatalogue.PlanLimitReached,
                $"The {full.Plan} plan allows {full.Max} active {(full.Max == 1 ? "store" : "stores")}. Deactivate one or move the tenant to a larger plan.")
            : null;

    private static async Task<ProblemHttpResult?> RefusalAsync(
        DemoDbContext db, Guid tenantId, HttpContext context, CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can look at stores but not change them.");
        }

        return await FindTenantAsync(db, tenantId, cancellationToken) switch
        {
            null => NoTenant(),
            { IsSeeded: true } => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "This is one of the demo's shared restaurants, so its stores can't change."),
            _ => null,
        };
    }

    private static Task<Tenant?> FindTenantAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.Tenants.SingleOrDefaultAsync(tenant => tenant.Id == tenantId && tenant.Status != TenantStatus.Deleted, cancellationToken);

    private static Task<string> CurrencyAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.Tenants.Where(tenant => tenant.Id == tenantId).Select(tenant => tenant.Currency).SingleAsync(cancellationToken);

    private static Dictionary<string, string[]> Problems(string timeZone, Market taxMarket, string currency)
    {
        var errors = new Dictionary<string, string[]>();
        if (!TenantRules.IsTimeZone(timeZone))
        {
            errors[nameof(AddStoreRequest.TimeZone)] = ["Choose an IANA time zone, such as America/New_York."];
        }

        if (!Enum.IsDefined(taxMarket))
        {
            errors[nameof(AddStoreRequest.TaxMarket)] = ["Choose US or AU."];
        }
        else if (!taxMarket.Currencies().Contains(currency))
        {
            errors[nameof(AddStoreRequest.TaxMarket)] = [$"This restaurant's prices are in {currency}, which doesn't fit this tax market."];
        }

        return errors;
    }

    private static Ok<StoreResponse> Respond(HttpContext context, Store store)
    {
        var response = ToResponse(store);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static StoreResponse ToResponse(Store store) =>
        new(store.Id, store.Slug, store.Name, store.TimeZone, store.TaxMarket, store.Status, ETags.For(store.RowVersion));

    private static ProblemHttpResult NoTenant() => ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.");

    private static ProblemHttpResult PreconditionFailed() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The store changed since you opened it. Reload it and try again.");
}

/// <summary>A tenant's stores, by name.</summary>
public sealed record StoreListResponse(IReadOnlyList<StoreResponse> Stores);

/// <summary>One store as platform staff see it.</summary>
/// <param name="Id">The store's id.</param>
/// <param name="Slug">Its path on the tenant's host; it can't change.</param>
/// <param name="Name">The store's name.</param>
/// <param name="TimeZone">Its IANA time zone.</param>
/// <param name="TaxMarket">The tax rules it sells under.</param>
/// <param name="Status">Active, or inactive when it doesn't take orders.</param>
/// <param name="Etag">The store's version, for If-Match.</param>
public sealed record StoreResponse(Guid Id, string Slug, string Name, string TimeZone, Market TaxMarket, StoreStatus Status, string Etag);

/// <summary>A new store.</summary>
public sealed record AddStoreRequest
{
    /// <summary>The path, such as <c>austin</c>: 3–63 lower-case letters, digits and hyphens, not reserved. It can't change later.</summary>
    [Required]
    [MaxLength(TenantRules.SlugMaxLength + 10)]
    public required string Slug { get; init; }

    /// <summary>The store's name.</summary>
    [Required]
    [MaxLength(TenantRules.NameMaxLength + 10)]
    public required string Name { get; init; }

    /// <summary>An IANA time zone, such as <c>America/New_York</c>.</summary>
    [Required]
    [MaxLength(64)]
    public required string TimeZone { get; init; }

    /// <summary>The tax market: US, or AU for Australia and New Zealand.</summary>
    public required Market TaxMarket { get; init; }
}

/// <summary>A store's new time zone and tax market; send both.</summary>
public sealed record UpdateStoreRequest
{
    /// <summary>An IANA time zone, such as <c>America/New_York</c>.</summary>
    [Required]
    [MaxLength(64)]
    public required string TimeZone { get; init; }

    /// <summary>The tax market: US, or AU for Australia and New Zealand.</summary>
    public required Market TaxMarket { get; init; }
}
