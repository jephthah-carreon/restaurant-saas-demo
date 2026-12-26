using Demo.Api.Access;
using Demo.Api.Endpoints;
using Demo.Api.Idempotency;
using Demo.Api.PlatformAuth;
using Demo.Api.Security;
using Demo.Data;
using Demo.IntegrationTests.Idempotency;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests.Hosting;

internal static class TestEndpoints
{
    public static readonly DateTimeOffset SampleInstant = new(2026, 12, 5, 10, 30, 0, TimeSpan.FromHours(8));

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/test/json/echo", (JsonProbe probe) => TypedResults.Ok(probe)).DisableCsrfDefences();
        endpoints.MapGet("/test/json/sample", () => TypedResults.Ok(new JsonProbe(3, ProbeStatus.OnHold, SampleInstant, null)));
        endpoints.MapGet("/test/throw", Ok () => throw new InvalidOperationException("Test failure."));
        endpoints.MapGet("/test/request", (HttpContext context) =>
            TypedResults.Ok(new RequestProbe(context.Request.Scheme, context.Connection.RemoteIpAddress?.ToString())));
        endpoints.MapGet("/test/signed-in", (HttpContext context) => TypedResults.Ok(context.User.Identity?.IsAuthenticated == true));
        endpoints.MapGet("/test/problems/uncatalogued", () => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["code"] = "made.up" }));
        endpoints.MapGet("/test/problems/unauthorized", () => TypedResults.Unauthorized());
        endpoints.MapGet("/test/problems/bound", (int count) => TypedResults.Ok(count));
        endpoints.MapGet("/test/problems/crash", IResult () => throw new InvalidOperationException("Test crash."));
        endpoints.MapGet("/test/docs/storefront", () => TypedResults.NoContent()).WithGroupName("storefront");
        endpoints.MapGet("/test/docs/auth", () => TypedResults.NoContent()).WithGroupName("auth");

        var groups = ApiRouteGroups.Map(endpoints);
        foreach (var group in new[] { groups.Storefront, groups.Backoffice, groups.Auth, groups.Platform, groups.Webhooks })
        {
            group.MapGet("/probe", NoContent () => TypedResults.NoContent()).AllowAnonymousAccess();
            group.MapMethods("/probe", ["POST", "PUT", "PATCH", "DELETE"], NoContent () => TypedResults.NoContent())
                .AllowAnonymousAccess();
        }

        groups.Restaurant.MapGet("/test/host", NoContent () => TypedResults.NoContent()).AllowAnonymousAccess();
        groups.Hubs.MapGet("/test/host", NoContent () => TypedResults.NoContent()).AllowAnonymousAccess();
        groups.Restaurant.MapPost("/test/once/{name}", OnceProbes.RunAsync).AllowAnonymousAccess().RequiresIdempotencyKey();
        groups.Backoffice.MapPost("/test/once/{name}", OnceProbes.RunAsync).RequireSignedIn().RequiresIdempotencyKey();

        foreach (var group in new[] { groups.Backoffice, groups.Platform })
        {
            group.MapGet("/test/login", async (DemoDbContext db, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await db.Database.SqlQuery<string>($"SELECT SUSER_SNAME() AS Value").SingleAsync(cancellationToken)))
                .AllowAnonymousAccess();
        }

        groups.Platform.MapGet("/test/audit-actor", (AuditContextHolder audit) => TypedResults.Ok(new AuditActorProbe(
                audit.Current!.ActorType, audit.Current.ActorId, audit.Current.ActorName, audit.Current.UserId)))
            .AllowAnonymousAccess();
        groups.Platform.MapGet("/test/step-up", NoContent () => TypedResults.NoContent()).RequirePlatformStaff().RequireRecentMfa();

        groups.Backoffice.MapGet("/test/scope", async (ITenantContext tenant, DemoDbContext db, CancellationToken cancellationToken) =>
            TypedResults.Ok(new ScopeProbe(
                tenant.TenantId,
                await db.Stores.Select(store => store.Slug).ToListAsync(cancellationToken),
                await db.Database.SqlQuery<string>($"SELECT Slug AS Value FROM app.Store").ToListAsync(cancellationToken))))
            .AllowAnonymousAccess();
        groups.Backoffice.MapGet("/test/needs-reports", () => TypedResults.NoContent()).RequirePermission(Permissions.Reports.Read);
        groups.Backoffice.MapGet("/test/undeclared", () => TypedResults.NoContent());
        groups.Platform.MapGet("/test/undeclared", () => TypedResults.NoContent());
        groups.Backoffice.MapGroup("/test/nested").RequirePermission(Permissions.Reports.Read)
            .MapGet("/", () => TypedResults.NoContent()).RequirePermission(Permissions.Menus.Read);

        var stores = groups.Backoffice.MapGroup("/test/stores").RequireSignedIn();
        stores.MapGet("/", async (DemoDbContext db, CancellationToken cancellationToken) =>
            TypedResults.Ok(await db.Stores.OrderBy(store => store.Slug).Select(store => store.Slug).ToListAsync(cancellationToken)));
        stores.MapGet("/{id:guid}", async Task<Results<Ok<string>, NotFound>> (Guid id, DemoDbContext db, CancellationToken cancellationToken) =>
            await db.Stores.Where(store => store.Id == id).Select(store => store.Slug).SingleOrDefaultAsync(cancellationToken) is { } slug
                ? TypedResults.Ok(slug)
                : TypedResults.NotFound());
        stores.MapPut("/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, DemoDbContext db, CancellationToken cancellationToken) =>
        {
            if (await db.Stores.SingleOrDefaultAsync(store => store.Id == id, cancellationToken) is not { } store)
            {
                return TypedResults.NotFound();
            }

            store.Name = $"{store.Slug} renamed";
            await db.SaveChangesAsync(cancellationToken);
            return TypedResults.NoContent();
        });
        groups.Backoffice.MapGet("/test/audit-context", (AuditContextHolder audit) =>
            TypedResults.Ok(new AuditContextProbe(audit.Current?.ActorType.ToString(), audit.Current?.ActorId, audit.Current?.DemoSessionId)))
            .AllowAnonymousAccess();
        groups.Backoffice.MapPut("/test/tenant-wide", () => TypedResults.NoContent()).RequireSignedIn().RequireAllStores();
    }
}

/// <summary>The request's audit context, as the audit context middleware set it.</summary>
/// <param name="ActorType">Who acted.</param>
/// <param name="ActorId">Their membership, when they are staff.</param>
/// <param name="DemoSessionId">The demo persona session behind the request, if any.</param>
public sealed record AuditContextProbe(string? ActorType, Guid? ActorId, Guid? DemoSessionId);

/// <summary>A body that exercises every JSON rule.</summary>
/// <param name="Count">A number that must be sent as a JSON number.</param>
/// <param name="Status">An enum sent as a camelCase string.</param>
/// <param name="At">An instant that must carry an offset.</param>
/// <param name="Note">An optional note, written as null when absent.</param>
public sealed record JsonProbe(int Count, ProbeStatus Status, DateTimeOffset At, string? Note);

/// <summary>A test enum with a multi-word member.</summary>
public enum ProbeStatus
{
    Active,
    OnHold,
}

/// <summary>The tenant a request was scoped to, and the stores it could see.</summary>
/// <param name="TenantId">The scope's tenant.</param>
/// <param name="EfStores">Store slugs read through EF Core, under its tenant filter.</param>
/// <param name="SqlStores">Store slugs read with raw SQL, under row-level security alone.</param>
public sealed record ScopeProbe(Guid? TenantId, IReadOnlyList<string> EfStores, IReadOnlyList<string> SqlStores);

/// <summary>The request's audit actor, as the audit context names it.</summary>
public sealed record AuditActorProbe(ActorType ActorType, Guid? ActorId, string ActorName, Guid? UserId);

/// <summary>What the API saw of the incoming request.</summary>
/// <param name="Scheme">The request scheme after forwarded headers.</param>
/// <param name="RemoteIp">The client address after forwarded headers.</param>
public sealed record RequestProbe(string Scheme, string? RemoteIp);
