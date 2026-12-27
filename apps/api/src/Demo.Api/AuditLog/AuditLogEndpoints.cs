using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.AuditLog;

/// <summary>
/// The restaurant's own audit log (D1.2l): every entry of its chain, support sessions and their reasons included. Needs
/// <c>audit.read</c>, which a support session never has, and every store: an entry doesn't say which store it is about.
/// </summary>
internal static class AuditLogEndpoints
{
    public static void Map(RouteGroupBuilder backoffice)
    {
        backoffice.MapGet("/audit", ListAsync)
            .WithTags("Audit log")
            .RequirePermission(Permissions.Audit.Read)
            .RequireAllStores()
            .NeverCached()
            .WithSummary("The restaurant's audit log")
            .WithDescription("Newest first, 50 a page by default. Filter by actor, action (or a prefix ending in a dot), entity, support session and time. "
                + "Personal data shows as changed, without its values.")
            .ProducesValidationProblem();
    }

    private static async Task<Results<Ok<AuditLogPageResponse>, ValidationProblem>> ListAsync(
        [AsParameters] AuditLogQuery query, DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken)
    {
        if (AuditLogPages.Validate(query) is { Count: > 0 } errors)
        {
            return ApiProblems.Validation(errors);
        }

        var tenantId = tenant.TenantId;
        var (entries, next) = await AuditLogPages.PageAsync(
            db.AuditLog.AsNoTracking().Where(entry => entry.TenantId == tenantId), query, showClient: false, cancellationToken);
        return TypedResults.Ok(new AuditLogPageResponse(entries, next));
    }
}
