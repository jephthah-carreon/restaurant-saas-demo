using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Data;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.VisitorRestaurants;

/// <summary>
/// On the admin host, answers a demo admin 404 for the id of another visitor's restaurant (D1.2m), on every endpoint
/// with a tenant's id in its route, and the same for an id no tenant has. The platform's own staff see them all.
/// </summary>
internal sealed class VisitorRestaurantFilter(DemoDbContext db, UserManager<PlatformUser> users) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        return PlatformSession.IsDemo(http.User)
            && TenantIdOf(http) is { } tenantId
            && !await IsVisibleAsync(db, tenantId, VisitorOf(users, http), http.RequestAborted)
            ? ApiProblems.For(ErrorCatalogue.NotFound, "No tenant has this id.")
            : await next(context);
    }

    /// <summary>The signed-in admin's id, which marks a demo admin's own restaurant.</summary>
    public static Guid VisitorOf(UserManager<PlatformUser> users, HttpContext context) => Guid.Parse(users.GetUserId(context.User)!);

    private static Task<bool> IsVisibleAsync(DemoDbContext db, Guid tenantId, Guid visitorId, CancellationToken cancellationToken) =>
        db.Tenants.AnyAsync(tenant => tenant.Id == tenantId && (tenant.VisitorId == null || tenant.VisitorId == visitorId), cancellationToken);

    /// <summary>The tenant in the request's route, if it has one.</summary>
    public static Guid? TenantIdOf(HttpContext context)
    {
        var underTenants = context.Request.Path.StartsWithSegments("/api/platform/tenants", StringComparison.OrdinalIgnoreCase);
        var value = context.GetRouteValue("tenantId") ?? (underTenants ? context.GetRouteValue("id") : null);
        return Guid.TryParse(value?.ToString(), out var id) ? id : null;
    }
}
