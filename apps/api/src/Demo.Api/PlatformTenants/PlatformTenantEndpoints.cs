using System.ComponentModel.DataAnnotations;
using Demo.Api.Auth;
using Demo.Api.Concurrency;
using Demo.Api.Configuration;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.PlatformAuth;
using Demo.Api.PlatformUsers;
using Demo.Api.PromoCodes;
using Demo.Api.Text;
using Demo.Api.VisitorRestaurants;
using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Audit;
using Demo.Data.Connections;
using Demo.Data.Menus;
using Demo.Data.Support;
using Demo.Data.Tenancy;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Demo.Platform.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformTenants;

/// <summary>
/// Tenants as an account (D1.2g): platform staff list, create, edit, suspend, reactivate and delete them, across every
/// tenant (D6.5). Every change is an entry on the platform chain; the demo's own tenants keep their market, currency and
/// status (D1.2m).
/// </summary>
internal static class PlatformTenantEndpoints
{
    private const int MaxMoveAttempts = 3;

    private const string SeededReason = "This is one of the demo's shared restaurants, so it can't be suspended or deleted, or change market or currency.";

    public static void Map(RouteGroupBuilder platform)
    {
        var tenants = platform.MapGroup("/tenants")
            .WithTags("Tenants")
            .RequirePlatformStaff();

        tenants.MapGet("/", ListAsync)
            .WithSummary("List every tenant")
            .WithDescription("Each tenant that isn't deleted, by name, with its status, market and how many stores it has.");
        tenants.MapGet("/{id:guid}", GetAsync)
            .WithMetadata(new WorksFromCatalog())
            .WithSummary("One tenant")
            .WithDescription("The tenant with its hosts. The ETag header (and etag) is the version to send in If-Match when changing it.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
        tenants.MapPost("/", CreateAsync)
            .WithSummary("Create a tenant")
            .WithDescription("Adds the tenant, its host {slug}.<domain> and its placement in the main database. The slug can't change later. Not for demo admins.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        tenants.MapPut("/{id:guid}", UpdateAsync)
            .WithSummary("Change a tenant's name, market, currency or time zone")
            .WithDescription("Needs If-Match with the tenant's ETag. The demo's shared tenants keep their market and currency. A demo admin can't change one that staff made.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        tenants.MapPost("/{id:guid}/suspend", SuspendAsync)
            .WithMetadata(new WorksFromCatalog())
            .RequireRecentMfa()
            .WithSummary("Suspend a tenant")
            .WithDescription("Its hosts stop being served and every session in it ends. Needs MFA in the last 5 minutes. Suspending a suspended tenant changes nothing. Not for demo admins.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        tenants.MapPost("/{id:guid}/reactivate", ReactivateAsync)
            .WithMetadata(new WorksFromCatalog())
            .WithSummary("Reactivate a suspended tenant")
            .WithDescription("Its hosts are served again; ended sessions stay ended. Reactivating an active tenant changes nothing. Not for demo admins.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        tenants.MapDelete("/{id:guid}", DeleteAsync)
            .WithMetadata(new WorksFromCatalog())
            .RequireRecentMfa()
            .WithSummary("Delete a tenant")
            .WithDescription("A soft delete: the tenant leaves every list, its hosts stop being served, its sessions end and its slug stays taken. "
                + "A visitor's own restaurant is cleared away for good within a minute, which frees its slug. "
                + "Needs If-Match and MFA in the last 5 minutes. A demo admin can delete only their own.")
            .RequiresIfMatch()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Ok<TenantListResponse>> ListAsync(
        DemoDbContext db, UserManager<PlatformUser> users, HttpContext context, CancellationToken cancellationToken)
    {
        // A demo admin sees no other visitor's restaurant (D1.2m).
        var isDemo = PlatformSession.IsDemo(context.User);
        var me = VisitorRestaurantFilter.VisitorOf(users, context);
        var tenants = await db.Tenants
            .Where(tenant => tenant.Status != TenantStatus.Deleted)
            .Where(tenant => !isDemo || tenant.VisitorId == null || tenant.VisitorId == me)
            .OrderBy(tenant => tenant.Name)
            .ThenBy(tenant => tenant.Id)
            .Select(tenant => new
            {
                tenant.Id,
                tenant.Slug,
                tenant.Name,
                tenant.Status,
                tenant.Market,
                tenant.IsSeeded,
                StoreCount = db.TenantPlacements.Any(placement => placement.TenantId == tenant.Id && placement.DatabaseKey != DatabaseKeys.Main)
                    ? (int?)null
                    : db.Stores.IgnoreTenantFilter().Count(store => store.TenantId == tenant.Id),
                tenant.RowVersion,
            })
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new TenantListResponse([.. tenants.Select(tenant => new TenantSummaryResponse(
            tenant.Id, tenant.Slug, tenant.Name, tenant.Status, tenant.Market, tenant.IsSeeded, tenant.StoreCount, ETags.For(tenant.RowVersion)))]));
    }

    private static async Task<Results<Ok<TenantResponse>, ProblemHttpResult>> GetAsync(
        Guid id, DemoDbContext db, HttpContext context, CancellationToken cancellationToken) =>
        await FindAsync(db, id, cancellationToken) is { } tenant
            ? Respond(context, await DetailAsync(db, tenant, cancellationToken))
            : NotFound();

    private static async Task<Results<Created<TenantResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateTenantRequest request,
        DemoDbContext db,
        IAuditWriter audit,
        ITenantHostLookup hosts,
        TenantLoginScopes tenantScopes,
        IOptions<AppOptions> options,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can't create tenants yet.");
        }

        var slug = request.Slug.Trim();
        var errors = Problems(request.Name, request.Market, request.Currency, request.TimeZone);
        if (TenantRules.SlugProblems(slug) is { Count: > 0 } slugProblems)
        {
            errors[nameof(request.Slug)] = [.. slugProblems];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        if (await db.Tenants.AnyAsync(tenant => tenant.Slug == slug, cancellationToken))
        {
            return SlugTaken(slug);
        }

        var tenant = new Tenant
        {
            Slug = slug,
            Name = request.Name.Trim(),
            Market = request.Market,
            Currency = request.Currency,
            TimeZone = request.TimeZone,
        };
        var host = $"{slug}.{options.Value.BaseDomain}";
        db.Tenants.Add(tenant);
        db.TenantHosts.Add(new TenantHost { TenantId = tenant.Id, Host = host, IsPrimary = true });
        db.TenantPlacements.Add(new TenantPlacement { TenantId = tenant.Id, DatabaseKey = DatabaseKeys.Main, Region = options.Value.Region });
        audit.Record(Entry("tenant.created", tenant.Id, new { tenant.Slug, Market = tenant.Market.ToString(), tenant.Currency }));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return SlugTaken(slug);
        }

        await tenantScopes.RunAsync(tenant.Id, async services =>
        {
            var tenantDb = services.GetRequiredService<DemoDbContext>();
            await tenantDb.ProvisionRolesAsync(CancellationToken.None);
            await tenantDb.ProvisionMenuAsync(CancellationToken.None);
            return true;
        });
        await hosts.ForgetHostAsync(host, cancellationToken);
        var response = await DetailAsync(db, tenant, cancellationToken);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/platform/tenants/{tenant.Id}", response);
    }

    private static async Task<Results<Ok<TenantResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid id,
        UpdateTenantRequest request,
        DemoDbContext db,
        IAuditWriter audit,
        ITextFilter filter,
        TenantLoginScopes tenantScopes,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return PreconditionRequired();
        }

        if (await FindAsync(db, id, cancellationToken) is not { } tenant)
        {
            return NotFound();
        }

        if (IsStaffs(tenant) && PlatformSession.IsDemo(context.User))
        {
            return LookOnly();
        }

        if (kind == IfMatchKind.Unmatched || !version.AsSpan().SequenceEqual(tenant.RowVersion))
        {
            return PreconditionFailed();
        }

        var errors = Problems(request.Name, request.Market, request.Currency, request.TimeZone);
        var name = request.Name?.Trim() ?? string.Empty;
        if (errors.Count == 0 && PlatformSession.IsDemo(context.User) && name != tenant.Name)
        {
            (name, var unfit) = SharedText.Check(
                filter, name, "a name", reader: tenant.VisitorId is null ? SharedText.OtherVisitors : SharedText.Demo);
            if (unfit is not null)
            {
                errors[nameof(request.Name)] = [unfit];
            }
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        if (tenant.IsSeeded && (request.Market != tenant.Market || request.Currency != tenant.Currency))
        {
            return Seeded();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (request.Currency != tenant.Currency)
        {
            await db.LockUntilCommitAsync(TenantMenus.LockName(id), cancellationToken);
            if (await HasPricesAsync(db, id, cancellationToken))
            {
                return ApiProblems.For(
                    ErrorCatalogue.TenantCurrencyInUse, $"The menu, or a store's own menu, has prices in {tenant.Currency}. Clear the stores' prices and archive the priced items and options first.");
            }

            if (await db.TaxProfiles.IgnoreTenantFilter().AnyAsync(profile => profile.TenantId == id, cancellationToken))
            {
                return ApiProblems.For(
                    ErrorCatalogue.TenantCurrencyInUse, $"A store already has taxes set up for {tenant.Currency}, so the currency can't change.");
            }

            await db.LockUntilCommitAsync(PromoCodeEndpoints.LockName(id), cancellationToken);
            if (await db.PromoCodes.IgnoreTenantFilter()
                .AnyAsync(code => code.TenantId == id && (code.AmountMinor != null || code.MinimumMinor != null), cancellationToken))
            {
                return ApiProblems.For(
                    ErrorCatalogue.TenantCurrencyInUse, $"A promo code has an amount in {tenant.Currency}. The restaurant has to archive it first.");
            }

            if (await db.StorePaymentSettings.IgnoreTenantFilter().AnyAsync(row => row.TenantId == id && row.DeliveryFeeMinor > 0, cancellationToken))
            {
                return ApiProblems.For(
                    ErrorCatalogue.TenantCurrencyInUse, $"A store has a delivery fee in {tenant.Currency}. The restaurant has to set it to 0 first.");
            }

            // Its refunds go through the market's payment account, and its reports add up one currency.
            if (await db.Orders.IgnoreTenantFilter().AnyAsync(order => order.TenantId == id, cancellationToken))
            {
                return ApiProblems.For(
                    ErrorCatalogue.TenantCurrencyInUse, $"The restaurant has orders in {tenant.Currency}, so the currency can't change.");
            }
        }

        var storesMove = await db.Stores.IgnoreTenantFilter()
            .AnyAsync(store => store.TenantId == id && store.TaxMarket != request.Market, cancellationToken);
        if (storesMove)
        {
            // The platform's audit chain first, as every save here takes it before its rows.
            await db.LockPlatformAuditChainUntilCommitAsync(cancellationToken);
            var current = await db.Tenants
                .FromSql($"SELECT * FROM platform.Tenant WITH (UPDLOCK) WHERE Id = {id}")
                .AsNoTracking().Select(row => row.RowVersion).SingleOrDefaultAsync(cancellationToken);
            if (!current.AsSpan().SequenceEqual(version))
            {
                return PreconditionFailed();
            }

            await MoveStoresAsync(tenantScopes, id, request.Market, cancellationToken);
        }

        // The stores have moved for good by now, so the restaurant follows even if the caller has gone.
        var finish = storesMove ? CancellationToken.None : cancellationToken;
        var changes = new Dictionary<string, object>();
        Change(changes, "name", tenant.Name, name, value => tenant.Name = value);
        if (tenant.VisitorId is not null && changes.ContainsKey("name"))
        {
            // This entry outlives the restaurant, of which nothing else stays (D21.1 (4)).
            changes["name"] = new { From = NotKept, To = NotKept };
        }

        Change(changes, "market", tenant.Market.ToString(), request.Market.ToString(), _ => tenant.Market = request.Market);
        Change(changes, "currency", tenant.Currency, request.Currency, value => tenant.Currency = value);
        Change(changes, "timeZone", tenant.TimeZone, request.TimeZone, value => tenant.TimeZone = value);
        if (changes.Count > 0)
        {
            db.Entry(tenant).Property(row => row.RowVersion).OriginalValue = version;
            audit.Record(Entry("tenant.updated", tenant.Id, new { Changes = changes }));
            try
            {
                await db.SaveChangesAsync(finish);
            }
            catch (DbUpdateConcurrencyException)
            {
                return PreconditionFailed();
            }
        }

        await transaction.CommitAsync(finish);
        return Respond(context, await DetailAsync(db, tenant, cancellationToken));
    }

    /// <summary>
    /// Puts stores under another market's tax rules in the restaurant's new one. Only the restaurant's login may change them,
    /// so it is a transaction of its own. It comes before the restaurant's row is written, which other saves in the
    /// restaurant would wait for while this waits for them.
    /// </summary>
    private static Task<bool> MoveStoresAsync(TenantLoginScopes tenantScopes, Guid tenantId, Market market, CancellationToken cancellationToken) =>
        tenantScopes.RunAsync(tenantId, async services =>
        {
            var db = services.GetRequiredService<DemoDbContext>();
            for (var attempt = 1; ; attempt++)
            {
                foreach (var store in await db.Stores.AsTracking().Where(store => store.TaxMarket != market).ToListAsync(cancellationToken))
                {
                    store.TaxMarket = market;
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    return true;
                }
                catch (DbUpdateConcurrencyException) when (attempt < MaxMoveAttempts)
                {
                    db.ChangeTracker.Clear();
                }
            }
        });

    /// <summary>Whether anything on the menu has a price, shared or a store's own. Something free is free in any currency.</summary>
    private static async Task<bool> HasPricesAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken)
    {
        var items = db.MenuItems.IgnoreTenantFilter().Where(item => item.TenantId == tenantId);
        var options = db.ModifierOptions.IgnoreTenantFilter().Where(option => option.TenantId == tenantId);
        return await items.AnyAsync(item => item.BasePrice > 0 || db.StoreMenuItems.Any(row => row.MenuItemId == item.Id && row.Price > 0), cancellationToken)
            || await options.AnyAsync(
                option => option.PriceDelta > 0 || db.StoreModifierOptions.Any(row => row.ModifierOptionId == option.Id && row.PriceDelta > 0), cancellationToken);
    }

    private static async Task<Results<Ok<TenantResponse>, ProblemHttpResult>> SuspendAsync(
        Guid id,
        DemoDbContext db,
        IAuditWriter audit,
        BulkAudit bulk,
        SupportSessions support,
        ITenantHostLookup hosts,
        TenantLoginScopes tenantScopes,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } tenant)
        {
            return NotFound();
        }

        if (IsStaffs(tenant) && PlatformSession.IsDemo(context.User))
        {
            return LookOnly();
        }

        if (tenant.VisitorId is not null && PlatformSession.IsDemo(context.User))
        {
            return StaffOnly();
        }

        if (tenant.IsSeeded)
        {
            return Seeded();
        }

        if (tenant.Status == TenantStatus.Active)
        {
            tenant.Status = TenantStatus.Suspended;
            audit.Record(Entry("tenant.suspended", tenant.Id));
            if (await EndAsync(db, bulk, support, hosts, tenantScopes, tenant, time, cancellationToken) is { } conflict)
            {
                return conflict;
            }
        }

        return Respond(context, await DetailAsync(db, tenant, cancellationToken));
    }

    private static async Task<Results<Ok<TenantResponse>, ProblemHttpResult>> ReactivateAsync(
        Guid id,
        DemoDbContext db,
        IAuditWriter audit,
        ITenantHostLookup hosts,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } tenant)
        {
            return NotFound();
        }

        if (IsStaffs(tenant) && PlatformSession.IsDemo(context.User))
        {
            return LookOnly();
        }

        if (tenant.VisitorId is not null && PlatformSession.IsDemo(context.User))
        {
            return StaffOnly();
        }

        if (tenant.Status == TenantStatus.Suspended)
        {
            tenant.Status = TenantStatus.Active;
            audit.Record(Entry("tenant.reactivated", tenant.Id));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return ChangedWhileSaving();
            }

            foreach (var host in await HostNamesAsync(db, tenant.Id, cancellationToken))
            {
                await hosts.ForgetHostAsync(host, cancellationToken);
            }
        }

        return Respond(context, await DetailAsync(db, tenant, cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id,
        DemoDbContext db,
        IAuditWriter audit,
        BulkAudit bulk,
        SupportSessions support,
        ITenantHostLookup hosts,
        TenantLoginScopes tenantScopes,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return PreconditionRequired();
        }

        if (await FindAsync(db, id, cancellationToken) is not { } tenant)
        {
            return NotFound();
        }

        if (IsStaffs(tenant) && PlatformSession.IsDemo(context.User))
        {
            return LookOnly();
        }

        if (kind == IfMatchKind.Unmatched || !version.AsSpan().SequenceEqual(tenant.RowVersion))
        {
            return PreconditionFailed();
        }

        if (tenant.IsSeeded)
        {
            return Seeded();
        }

        db.Entry(tenant).Property(row => row.RowVersion).OriginalValue = version;
        tenant.Status = TenantStatus.Deleted;
        tenant.DeletedAtUtc = time.GetUtcNow().UtcDateTime;
        audit.Record(Entry("tenant.deleted", tenant.Id));
        return await EndAsync(db, bulk, support, hosts, tenantScopes, tenant, time, cancellationToken) is { } conflict
            ? conflict
            : TypedResults.NoContent();
    }

    /// <summary>
    /// Saves a suspend or delete together with the end of the tenant's open sessions, support sessions included, in one transaction, then stops
    /// serving its hosts. The platform login changes the sessions only through the named procedure (D6.5 (3)). A tenant with
    /// its own database has its sessions there, which are ended first: if the rest fails, everyone only signs in again.
    /// </summary>
    private static async Task<ProblemHttpResult?> EndAsync(
        DemoDbContext db,
        BulkAudit bulk,
        SupportSessions support,
        ITenantHostLookup hosts,
        TenantLoginScopes tenantScopes,
        Tenant tenant,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        if (await OwnDatabaseFilter.HasOwnDatabaseAsync(db, tenant.Id, cancellationToken))
        {
            await tenantScopes.RunAsync(tenant.Id, async services =>
            {
                await services.GetRequiredService<SessionStore>().RevokeAllAsync(cancellationToken);
                return true;
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await support.LockTenantAsync(tenant.Id, cancellationToken);
        await support.EndAllAsync(
            support.NotEnded.Where(session => session.TenantId == tenant.Id), SupportSessionEnd.Revoked, cancellationToken);
        try
        {
            await bulk.ExecuteSqlAsync(
                $"EXEC ops.EndTenantSessions @TenantId = {tenant.Id}, @EndedAtUtc = {now}",
                new AuditIntent("tenant.sessions_ended", "UserSession", tenant.Id.ToString("D")),
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return tenant.Status == TenantStatus.Deleted ? PreconditionFailed() : ChangedWhileSaving();
        }

        await transaction.CommitAsync(cancellationToken);

        await hosts.ForgetTenantAsync(tenant.Id, cancellationToken);
        return null;
    }

    private static Task<Tenant?> FindAsync(DemoDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Tenants.SingleOrDefaultAsync(tenant => tenant.Id == id && tenant.Status != TenantStatus.Deleted, cancellationToken);

    private static Task<List<string>> HostNamesAsync(DemoDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.TenantHosts.Where(host => host.TenantId == tenantId).Select(host => host.Host).ToListAsync(cancellationToken);

    private static async Task<TenantResponse> DetailAsync(DemoDbContext db, Tenant tenant, CancellationToken cancellationToken)
    {
        var hosts = await db.TenantHosts
            .Where(host => host.TenantId == tenant.Id)
            .OrderByDescending(host => host.IsPrimary)
            .ThenBy(host => host.Host)
            .Select(host => new TenantHostResponse(host.Host, host.IsPrimary))
            .ToListAsync(cancellationToken);
        int? storeCount = await OwnDatabaseFilter.HasOwnDatabaseAsync(db, tenant.Id, cancellationToken)
            ? null
            : await db.Stores.IgnoreTenantFilter().CountAsync(store => store.TenantId == tenant.Id, cancellationToken);
        return new TenantResponse(
            tenant.Id,
            tenant.Slug,
            tenant.Name,
            tenant.Market,
            tenant.Currency,
            tenant.TimeZone,
            tenant.Status,
            tenant.IsSeeded,
            tenant.VisitorId is not null,
            storeCount,
            hosts,
            new DateTimeOffset(tenant.CreatedAtUtc, TimeSpan.Zero),
            ETags.For(tenant.RowVersion));
    }

    private static Ok<TenantResponse> Respond(HttpContext context, TenantResponse tenant)
    {
        context.Response.Headers.ETag = tenant.Etag;
        return TypedResults.Ok(tenant);
    }

    private static Dictionary<string, string[]> Problems(string name, Market market, string currency, string timeZone)
    {
        var errors = new Dictionary<string, string[]>();
        if (name.Trim().Length is 0 or > TenantRules.NameMaxLength)
        {
            errors[nameof(CreateTenantRequest.Name)] = [$"Enter a name of up to {TenantRules.NameMaxLength} characters."];
        }

        if (!Enum.IsDefined(market))
        {
            errors[nameof(CreateTenantRequest.Market)] = ["Choose US or AU."];
        }
        else if (!market.Currencies().Contains(currency))
        {
            errors[nameof(CreateTenantRequest.Currency)] = [$"Use {string.Join(" or ", market.Currencies())} for this market."];
        }

        if (!TenantRules.IsTimeZone(timeZone))
        {
            errors[nameof(CreateTenantRequest.TimeZone)] = ["Choose a time zone such as America/New_York."];
        }

        return errors;
    }

    private const string NotKept = "(not kept)";

    private static void Change(Dictionary<string, object> changes, string field, string before, string after, Action<string> apply)
    {
        if (before != after)
        {
            changes[field] = new { From = before, To = after };
            apply(after);
        }
    }

    private static AuditIntent Entry(string action, Guid tenantId, object? details = null) =>
        new(action, nameof(Tenant), tenantId.ToString("D"), Details: details);

    private static ProblemHttpResult NotFound() => ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.");

    /// <summary>Whether platform staff made it: not one of the demo's shared restaurants, nor a visitor's own.</summary>
    private static bool IsStaffs(Tenant tenant) => !tenant.IsSeeded && tenant.VisitorId is null;

    private static ProblemHttpResult LookOnly() =>
        ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can look at this restaurant but not change it.");

    /// <summary>A suspended restaurant is one that staff stopped, so its visitor can't start it again.</summary>
    private static ProblemHttpResult StaffOnly() =>
        ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Only the platform's own staff can suspend or reactivate a visitor's restaurant.");

    private static ProblemHttpResult Seeded() => ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SeededReason);

    private static ProblemHttpResult SlugTaken(string slug) =>
        ApiProblems.For(ErrorCatalogue.TenantSlugTaken, $"Another tenant has the slug {slug}. Slugs stay taken after a tenant is deleted.");

    private static ProblemHttpResult PreconditionRequired() =>
        ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send If-Match with the ETag of the tenant you read.");

    private static ProblemHttpResult PreconditionFailed() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "Someone changed this tenant since you opened it. Reload it to see their change.");

    private static ProblemHttpResult ChangedWhileSaving() =>
        ApiProblems.For(ErrorCatalogue.Conflict, "The tenant changed while saving this. Try again.");
}

/// <summary>Every tenant that isn't deleted, by name.</summary>
/// <param name="Tenants">The tenants.</param>
public sealed record TenantListResponse(IReadOnlyList<TenantSummaryResponse> Tenants);

/// <summary>One tenant in the list.</summary>
/// <param name="Id">The tenant's id.</param>
/// <param name="Slug">The tenant's slug, its host label.</param>
/// <param name="Name">The restaurant's name.</param>
/// <param name="Status">Active or suspended.</param>
/// <param name="Market">The tax market.</param>
/// <param name="IsSeeded">One of the demo's shared restaurants.</param>
/// <param name="StoreCount">How many stores it has, archived ones not counted; <see langword="null"/> when its data is in a database of its own.</param>
/// <param name="Etag">The tenant's version, for If-Match.</param>
public sealed record TenantSummaryResponse(
    Guid Id, string Slug, string Name, TenantStatus Status, Market Market, bool IsSeeded, int? StoreCount, string Etag);

/// <summary>One tenant as platform staff see it.</summary>
/// <param name="Id">The tenant's id.</param>
/// <param name="Slug">The tenant's slug, its host label; it can't change.</param>
/// <param name="Name">The restaurant's name.</param>
/// <param name="Market">The tax market.</param>
/// <param name="Currency">The ISO 4217 code its amounts are in.</param>
/// <param name="TimeZone">Its IANA time zone.</param>
/// <param name="Status">Active or suspended.</param>
/// <param name="IsSeeded">One of the demo's shared restaurants: it can't be suspended or deleted, or change market or currency.</param>
/// <param name="IsVisitors">A demo admin's own restaurant, which only the platform's own staff can suspend or reactivate.</param>
/// <param name="StoreCount">How many stores it has, archived ones not counted; <see langword="null"/> when its data is in a database of its own.</param>
/// <param name="Hosts">The host names it is served at, the primary one first.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="Etag">The tenant's version, for If-Match.</param>
public sealed record TenantResponse(
    Guid Id,
    string Slug,
    string Name,
    Market Market,
    string Currency,
    string TimeZone,
    TenantStatus Status,
    bool IsSeeded,
    bool IsVisitors,
    int? StoreCount,
    IReadOnlyList<TenantHostResponse> Hosts,
    DateTimeOffset CreatedAt,
    string Etag);

/// <summary>A host name a tenant is served at.</summary>
/// <param name="Host">The host name.</param>
/// <param name="IsPrimary">The host its links and emails use.</param>
public sealed record TenantHostResponse(string Host, bool IsPrimary);

/// <summary>A new tenant.</summary>
public sealed record CreateTenantRequest
{
    /// <summary>The host label, such as <c>harbor-grill</c>: 3–63 lower-case letters, digits and hyphens, not reserved. It can't change later.</summary>
    [Required]
    [MaxLength(TenantRules.SlugMaxLength + 10)]
    public required string Slug { get; init; }

    /// <summary>The restaurant's name.</summary>
    [Required]
    [MaxLength(TenantRules.NameMaxLength + 10)]
    public required string Name { get; init; }

    /// <summary>The tax market: US, or AU for Australia and New Zealand.</summary>
    public required Market Market { get; init; }

    /// <summary>USD for the US market; AUD or NZD for AU.</summary>
    [Required]
    [MaxLength(3)]
    public required string Currency { get; init; }

    /// <summary>An IANA time zone, such as <c>America/New_York</c>.</summary>
    [Required]
    [MaxLength(64)]
    public required string TimeZone { get; init; }
}

/// <summary>A tenant's new name, market, currency and time zone; send them all.</summary>
public sealed record UpdateTenantRequest
{
    /// <summary>The restaurant's name.</summary>
    [Required]
    [MaxLength(TenantRules.NameMaxLength + 10)]
    public required string Name { get; init; }

    /// <summary>The tax market: US, or AU for Australia and New Zealand.</summary>
    public required Market Market { get; init; }

    /// <summary>USD for the US market; AUD or NZD for AU.</summary>
    [Required]
    [MaxLength(3)]
    public required string Currency { get; init; }

    /// <summary>An IANA time zone, such as <c>America/New_York</c>.</summary>
    [Required]
    [MaxLength(64)]
    public required string TimeZone { get; init; }
}
