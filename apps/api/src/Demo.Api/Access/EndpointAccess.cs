using System.Security.Claims;
using Demo.Api.Support;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Demo.Api.Access;

public enum EndpointAccessKind
{
    /// <summary>Signed-in staff whose role holds <see cref="EndpointAccess.Permission"/>.</summary>
    Permission,

    /// <summary>Any signed-in staff member, whatever their role.</summary>
    SignedIn,

    /// <summary>Anyone, signed in or not.</summary>
    Anonymous,
}

/// <summary>
/// Endpoint metadata: who may call the endpoint (D8.3 (1)). Every API endpoint carries one; an endpoint without it is
/// refused, and EndpointAccessCoverageTests fails.
/// </summary>
public sealed record EndpointAccess(EndpointAccessKind Kind, string? Permission = null);

public static class EndpointAccessExtensions
{
    /// <summary>
    /// Lets in signed-in staff whose role holds the permission; others get 403 <c>permission.denied</c>. Declared on a
    /// group and again on an endpoint, the member needs every permission declared.
    /// </summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        if (!PermissionCatalogue.Contains(permission))
        {
            throw new ArgumentException($"'{permission}' is not a permission in the catalogue.", nameof(permission));
        }

        return builder.RequireAuthorization()
            .WithMetadata(new EndpointAccess(EndpointAccessKind.Permission, permission))
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(ProblemDetails), ["application/problem+json"]))
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(ProblemDetails), ["application/problem+json"]));
    }

    /// <summary>Lets in any signed-in staff member, under the default policy or the one named.</summary>
    public static TBuilder RequireSignedIn<TBuilder>(this TBuilder builder, string? policy = null)
        where TBuilder : IEndpointConventionBuilder
    {
        var authorized = policy is null ? builder.RequireAuthorization() : builder.RequireAuthorization(policy);
        return authorized.WithMetadata(new EndpointAccess(EndpointAccessKind.SignedIn));
    }

    /// <summary>Lets anyone in; the endpoint itself decides what an anonymous caller sees.</summary>
    public static TBuilder AllowAnonymousAccess<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AllowAnonymousAttribute(), new EndpointAccess(EndpointAccessKind.Anonymous));

    /// <summary>
    /// Marks a tenant-wide change: a member who works in only some stores gets 403 <c>permission.all_stores_required</c>
    /// (D6.4). Reads of tenant-wide data stay open to them. It adds to a <see cref="RequirePermission{TBuilder}"/> or
    /// <see cref="RequireSignedIn{TBuilder}"/> declaration and isn't one: alone, the endpoint is refused as undeclared.
    /// </summary>
    public static TBuilder RequireAllStores<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization()
            .WithMetadata(AllStoresRequired.Instance)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(ProblemDetails), ["application/problem+json"]));

    /// <summary>Makes the group's endpoints subject to <see cref="EndpointAccessMiddleware"/>: undeclared ones are refused.</summary>
    internal static RouteGroupBuilder EnforceEndpointAccess(this RouteGroupBuilder group) =>
        group.WithMetadata(EndpointAccessEnforced.Instance);

    /// <summary>Runs each enforced endpoint's access check after authorization and before the request body is read.</summary>
    internal static IApplicationBuilder UseEndpointAccess(this IApplicationBuilder app) => app.UseMiddleware<EndpointAccessMiddleware>();
}

/// <summary>Endpoint metadata: the endpoint changes tenant-wide data, so the caller needs every store.</summary>
internal sealed class AllStoresRequired
{
    public static AllStoresRequired Instance { get; } = new();
}

/// <summary>Endpoint metadata: the endpoint belongs to an API group, so it must declare its access.</summary>
internal sealed class EndpointAccessEnforced
{
    public static EndpointAccessEnforced Instance { get; } = new();
}

/// <summary>
/// Enforces each API endpoint's <see cref="EndpointAccess"/>. It runs as middleware, after authentication and the
/// authorization policy but before the endpoint binds its parameters, so a caller without the permission gets 403 even
/// when the body is malformed. A session from another tenant passes through to the tenant filter, which answers 404.
/// For signed-in staff it also sets the scope's stores to the member's (none without a membership), so the store scope
/// filter and the save check see them (D6.4). On the admin host, with no tenant, a declared permission is refused,
/// since only restaurant members hold permissions. A support session (D1.2k) is refused a change with
/// <c>support.read_only</c>, recorded in the tenant's audit log, until its admin allows changes (D1.2i); then it may make
/// the changes its permission set covers. It is always refused an endpoint for signed-in staff, such as their own MFA, and
/// a change through an endpoint open to anyone, unless the endpoint allows it.
/// </summary>
internal sealed class EndpointAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context, IMemberAccessProvider members, ITenantContext tenant, StoreScopeContext storeScope, SupportVisits visits,
        DemoDbContext db)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<HubMetadata>() is not null && IsOtherTenantsSession(context.User, tenant))
        {
            // Endpoint filters don't run for a hub, so the tenant filter wouldn't stop it.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (endpoint?.Metadata.GetMetadata<EndpointAccessEnforced>() is null || IsOtherTenantsSession(context.User, tenant))
        {
            await next(context);
            return;
        }

        var declared = endpoint.Metadata.GetOrderedMetadata<EndpointAccess>();
        if (declared.Count == 0)
        {
            await Denied(permission: null).ExecuteAsync(context);
            return;
        }

        var support = SupportAuthentication.Caller(context.User) is { } caller && endpoint.Metadata.GetMetadata<SupportSessionAllowed>() is null
            ? caller
            : null;
        if (support is not null && !IsSafe(context.Request.Method)
            && !(SupportAuthentication.Visit(context)?.ChangesAllowed == true && declared.Any(access => access.Kind == EndpointAccessKind.Permission)))
        {
            visits.RecordWriteRefused(support.SessionId, context.Request.Method, (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? context.Request.Path);
            await db.SaveChangesAsync(context.RequestAborted);
            await AccessProblems.SupportReadOnly().ExecuteAsync(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated == true && declared.Any(access => access.Kind != EndpointAccessKind.Anonymous))
        {
            var member = tenant.TenantId is null ? null : await members.GetAsync(context.RequestAborted);
            if (tenant.TenantId is not null)
            {
                storeScope.Use(member?.Stores ?? StoreScope.None);
            }

            var required = declared.Where(access => access.Kind == EndpointAccessKind.Permission).Select(access => access.Permission!);
            if (support is not null && !required.Any())
            {
                await AccessProblems.PermissionDenied("A support session can't use this; it's for the restaurant's own staff.", permission: null)
                    .ExecuteAsync(context);
                return;
            }

            if (required.FirstOrDefault(permission => member?.Has(permission) != true) is { } missing)
            {
                if (support is not null && !IsSafe(context.Request.Method))
                {
                    visits.RecordWriteRefused(support.SessionId, context.Request.Method, (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? context.Request.Path);
                    await db.SaveChangesAsync(context.RequestAborted);
                }

                await Denied(missing).ExecuteAsync(context);
                return;
            }

            if (endpoint.Metadata.GetMetadata<AllStoresRequired>() is not null && member?.Stores.AllStores != true)
            {
                await AccessProblems.AllStoresRequired().ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }

    private static bool IsSafe(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    internal static bool IsOtherTenantsSession(ClaimsPrincipal user, ITenantContext tenant) =>
        user.Identity?.IsAuthenticated == true
        && tenant.TenantId is not null
        && (!Guid.TryParse(user.FindFirst(TenantClaimTypes.TenantId)?.Value, out var sessionTenant) || sessionTenant != tenant.TenantId);

    private static ProblemHttpResult Denied(string? permission) => AccessProblems.PermissionDenied(
        permission is null
            ? "This endpoint declares no access rule, so it is refused."
            : $"Your role doesn't include the {permission} permission.",
        permission);
}
