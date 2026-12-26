using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Configuration;
using Demo.Api.DemoSignIn;
using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Api.PlatformUsers;
using Demo.Api.RateLimiting;
using Demo.Api.Security;
using Demo.Api.Tenancy;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Connections;
using Demo.Data.Tenancy;
using Demo.Features.DemoRestaurants;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Demo.Platform.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Api.VisitorRestaurants;

/// <summary>
/// A demo admin's own restaurant (D1.2m): it takes one of the demo's places (D10.2), starts ready to order from, and
/// opens only in the browser of the visitor who made it.
/// </summary>
internal static class VisitorRestaurantEndpoints
{
    public static void MapPlatform(RouteGroupBuilder platform)
    {
        var mine = platform.MapGroup("/visitor-restaurant")
            .WithTags("Demo")
            .RequirePlatformStaff()
            .AddEndpointFilter(OnlyDemoAdmins);

        mine.MapGet("/", GetAsync)
            .WithSummary("Your own demo restaurant")
            .WithDescription("The restaurant this demo admin made, if any, and how many of the demo's places are free. 404 for anyone but a demo admin.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        mine.MapPost("/", CreateAsync)
            .WithSummary("Make a demo restaurant of your own")
            .WithDescription("Takes a free place, demo-01 to demo-20, and sets up a store that is open day and night, with a menu and taxes. "
                + "One at a time for each visitor. It lasts up to 24 hours, or until nobody has had it open for two. When an earlier try stopped halfway, sending this again finishes that "
                + "restaurant and leaves its name and market as they are.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        mine.MapPost("/link", LinkAsync)
            .WithSummary("Get a link into your restaurant")
            .WithDescription("Opens the restaurant in the browser that follows it within a minute, until the restaurant ends. Every other "
                + "browser finds nothing at its address.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    public static void MapTenant(RouteGroupBuilder auth)
    {
        auth.MapPost("/visit", Visit)
            .WithRateLimit(RateLimits.SignIn)
            .AddEndpointFilter(DemoSignInEndpoints.OnlyWhenEnabled)
            .AllowAnonymousAccess()
            .DisableCsrfDefences()
            .WithMetadata(new SwapsVisitCode())
            .WithTags("Demo")
            .WithSummary("Open a visitor's own restaurant in this browser")
            .WithDescription($"Swaps the code from the admin app's link, sent in {VisitorPasses.CodeHeader}, for a cookie. "
                + "404 for a code that is wrong, over a minute old or for another restaurant, as at an address nobody has.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async ValueTask<object?> OnlyDemoAdmins(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        PlatformSession.IsDemo(context.HttpContext.User) ? await next(context) : TypedResults.NotFound();

    private static async Task<Ok<VisitorRestaurantStatusResponse>> GetAsync(
        DemoDbContext db, UserManager<PlatformUser> users, HttpContext context, CancellationToken cancellationToken)
    {
        var freePlaces = await db.DemoSlots.CountAsync(slot => slot.TenantId == null, cancellationToken);
        var mine = await FindAsync(db, VisitorRestaurantFilter.VisitorOf(users, context), cancellationToken);
        return TypedResults.Ok(new VisitorRestaurantStatusResponse(
            mine is null ? freePlaces > 0 : mine.CanFinish,
            freePlaces,
            mine is null or { Tenant.Status: TenantStatus.Deleted } ? null : Respond(mine)));
    }

    private static async Task<Results<Created<VisitorRestaurantResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateVisitorRestaurantRequest request,
        DemoDbContext db,
        UserManager<PlatformUser> users,
        IAuditWriter audit,
        ITextFilter filter,
        VisitorRestaurantLimit limit,
        TenantLoginScopes scopes,
        ITenantHostLookup hosts,
        VisitorRestaurantUse use,
        IOptions<AppOptions> options,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var visitorId = VisitorRestaurantFilter.VisitorOf(users, context);
        var mine = await FindAsync(db, visitorId, cancellationToken);
        if (mine is null)
        {
            var errors = new Dictionary<string, string[]>();
            var (name, problem) = SharedText.Check(filter, request.Name ?? "", "a name", reader: SharedText.Demo);
            if (problem is not null)
            {
                errors[nameof(request.Name)] = [problem];
            }

            if (request.Market is not { } market || !Enum.IsDefined(market))
            {
                errors[nameof(request.Market)] = ["Choose US or AU."];
                return ApiProblems.Validation(errors);
            }

            if (errors.Count > 0)
            {
                return ApiProblems.Validation(errors);
            }

            // Places are given one at a time, so of two visitors after the last one only one gets it, and a visitor who
            // sends this twice gets one.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.LockUntilCommitAsync(DemoSlot.LockName, cancellationToken);
            if (await db.Tenants.AnyAsync(tenant => tenant.VisitorId == visitorId, cancellationToken))
            {
                return Used(isDeleted: false);
            }

            var slot = await db.DemoSlots.AsTracking()
                .Where(row => row.TenantId == null)
                .OrderBy(row => row.ReleasedAtUtc)
                .ThenBy(row => row.Slug)
                .FirstOrDefaultAsync(cancellationToken);
            if (slot is null)
            {
                return ApiProblems.For(
                    ErrorCatalogue.DemoRestaurantsFull, "Every place is taken. One comes free when another visitor's restaurant ends, so try again later.");
            }

            var seed = VisitorRestaurant.For(slot.Slug, name, market);
            var tenant = new Tenant
            {
                Slug = slot.Slug,
                Name = name,
                Market = market,
                Currency = seed.Currency,
                TimeZone = seed.Stores[0].TimeZone,
                VisitorId = visitorId,
            };
            db.Tenants.Add(tenant);
            db.TenantHosts.Add(new TenantHost { TenantId = tenant.Id, Host = $"{slot.Slug}.{options.Value.BaseDomain}", IsPrimary = true });
            db.TenantPlacements.Add(new TenantPlacement { TenantId = tenant.Id, DatabaseKey = DatabaseKeys.Main, Region = options.Value.Region });
            (slot.TenantId, slot.ClaimedAtUtc, slot.LastUsedAtUtc) = (tenant.Id, time.GetUtcNow().UtcDateTime, time.GetUtcNow().UtcDateTime);
            audit.Record(new AuditIntent(
                "tenant.created", nameof(Tenant), tenant.Id.ToString("D"), Details: new { tenant.Slug, Market = market.ToString(), tenant.Currency }));
            await db.SaveChangesAsync(cancellationToken);
            // Last, so only a restaurant that is there counts; without the commit nothing of it stays.
            if (limit.Take(context) is { } refused)
            {
                return refused;
            }

            await transaction.CommitAsync(CancellationToken.None);
            mine = await FindAsync(db, visitorId, cancellationToken);
        }

        if (mine is not { CanFinish: true, Tenant: var restaurant })
        {
            return Used(mine?.Tenant.Status == TenantStatus.Deleted);
        }

        if (!await use.NoteAsync(restaurant.Id, cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, "Your unfinished restaurant was cleared away. Make a new one.");
        }

        await SetUpAsync(scopes, restaurant);
        await hosts.ForgetHostAsync(mine.Host, cancellationToken);
        return TypedResults.Created("/api/platform/visitor-restaurant", Respond(mine with { IsReady = true }));
    }

    /// <summary>All of it or nothing, so a restaurant with its Owner has everything else too. A visitor who leaves the page doesn't stop it.</summary>
    private static Task<bool> SetUpAsync(TenantLoginScopes scopes, Tenant tenant) => scopes.RunAsync(tenant.Id, async services =>
    {
        var db = services.GetRequiredService<DemoDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
        await db.LockUntilCommitAsync($"visitor-restaurant:{tenant.Id:N}", CancellationToken.None);
        await services.GetRequiredService<DemoRestaurantSetup>()
            .AddAsync(VisitorRestaurant.For(tenant.Slug, tenant.Name, tenant.Market), CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
        return true;
    });

    private static async Task<Results<Ok<VisitorRestaurantLinkResponse>, ProblemHttpResult>> LinkAsync(
        DemoDbContext db,
        UserManager<PlatformUser> users,
        VisitorPasses passes,
        VisitorRestaurantUse use,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken) =>
        await FindAsync(db, VisitorRestaurantFilter.VisitorOf(users, context), cancellationToken) switch
        {
            null or { Tenant.Status: TenantStatus.Deleted } => ApiProblems.For(ErrorCatalogue.NotFound, "You have no restaurant."),
            { IsReady: false } => ApiProblems.For(ErrorCatalogue.Conflict, "Your restaurant isn't set up yet. Finish that first."),
            { Tenant.Status: not TenantStatus.Active } => ApiProblems.For(ErrorCatalogue.Conflict, "Your restaurant is suspended."),
            var mine when mine.EndsAt <= time.GetUtcNow() => ApiProblems.For(ErrorCatalogue.Conflict, "Your restaurant's day is over."),
            var mine when !await use.NoteAsync(mine.Tenant.Id, cancellationToken) => ApiProblems.For(ErrorCatalogue.NotFound, "You have no restaurant."),
            var mine => TypedResults.Ok(new VisitorRestaurantLinkResponse($"https://{mine.Host}/visit#code={passes.CodeFor(mine.Tenant.Id, mine.EndsAt)}")),
        };

    /// <summary>Reached only with a good code: <see cref="HostResolutionMiddleware"/> answers every other request.</summary>
    private static Results<NoContent, NotFound> Visit(VisitorPasses passes, HttpContext context)
    {
        var tenantId = HostResolutionMiddleware.TenantOf(context);
        if (passes.EndOf(context.Request, tenantId) is not { } endsAt)
        {
            return TypedResults.NotFound();
        }

        passes.SetCookie(context.Response, tenantId, endsAt);
        return TypedResults.NoContent();
    }

    private static async Task<Restaurant?> FindAsync(DemoDbContext db, Guid visitorId, CancellationToken cancellationToken)
    {
        var row = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.VisitorId == visitorId)
            .Select(tenant => new
            {
                Tenant = tenant,
                Host = db.TenantHosts.Where(host => host.TenantId == tenant.Id && host.IsPrimary).Select(host => host.Host).Single(),
                ClaimedAtUtc = db.DemoSlots.Where(slot => slot.TenantId == tenant.Id).Select(slot => slot.ClaimedAtUtc).SingleOrDefault() ?? tenant.CreatedAtUtc,
                IsReady = db.Memberships.IgnoreTenantFilter()
                    .Any(member => member.TenantId == tenant.Id && member.DemoPersonaKey == VisitorRestaurant.OwnerKey),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : new Restaurant(row.Tenant, row.Host, new DateTimeOffset(row.ClaimedAtUtc, TimeSpan.Zero) + DemoSlot.Lifetime, row.IsReady);
    }

    private static VisitorRestaurantResponse Respond(Restaurant mine) => new(
        mine.Tenant.Id, mine.Tenant.Name, mine.Host, mine.Tenant.Status, mine.IsReady, mine.EndsAt);

    private static ProblemHttpResult Used(bool isDeleted) => ApiProblems.For(ErrorCatalogue.DemoRestaurantUsed, isDeleted
        ? "Your last restaurant is still being cleared away. Try again in a minute."
        : "You've already made your restaurant. Each visitor gets one at a time.");

    private sealed record Restaurant(Tenant Tenant, string Host, DateTimeOffset EndsAt, bool IsReady)
    {
        /// <summary>It was made, but its set-up stopped halfway.</summary>
        public bool CanFinish => !IsReady && Tenant.Status == TenantStatus.Active;
    }
}

/// <summary>What a demo admin can do about a restaurant of their own.</summary>
/// <param name="CanCreate">Whether sending a new one would work: a place is free and you have none, or yours isn't finished.</param>
/// <param name="FreePlaces">How many of the demo's places are free.</param>
/// <param name="Restaurant">Yours; null when you have none.</param>
public sealed record VisitorRestaurantStatusResponse(bool CanCreate, int FreePlaces, VisitorRestaurantResponse? Restaurant);

/// <summary>A visitor's own restaurant.</summary>
/// <param name="TenantId">Its tenant id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Host">Its address, which opens only through a link from here.</param>
/// <param name="Status">Active or suspended.</param>
/// <param name="IsReady">Whether its set-up is finished.</param>
/// <param name="EndsAt">When it is deleted at the latest: two hours without a visit end it sooner.</param>
public sealed record VisitorRestaurantResponse(Guid TenantId, string Name, string Host, TenantStatus Status, bool IsReady, DateTimeOffset EndsAt);

/// <summary>A way into a visitor's own restaurant.</summary>
/// <param name="Url">Works for a minute. Add <c>&amp;to=manage</c> for the back office.</param>
public sealed record VisitorRestaurantLinkResponse(string Url);

/// <summary>A visitor's new restaurant.</summary>
public sealed record CreateVisitorRestaurantRequest
{
    /// <summary>Its name, up to 40 characters, without links, contact details, markup or bad language. Required.</summary>
    [MaxLength(200)]
    public string? Name { get; init; }

    /// <summary>US or AU: its currency, taxes and starting menu. Required.</summary>
    public Market? Market { get; init; }
}
