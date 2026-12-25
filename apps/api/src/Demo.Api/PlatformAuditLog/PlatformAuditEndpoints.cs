using System.ComponentModel;
using Demo.Api.AuditLog;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Data;
using Demo.Data.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.PlatformAuditLog;

/// <summary>
/// The platform's view of the audit log (D1.2l): every restaurant's entries and the platform-only ones, and a check of
/// every chain on demand (D5.3). A demo admin sees the shared demo restaurants and their own platform entries only.
/// </summary>
internal static class PlatformAuditEndpoints
{
    public const string PlatformOnly = "platform";

    public static void Map(RouteGroupBuilder platform)
    {
        var audit = platform.MapGroup("/audit")
            .WithTags("Platform audit log")
            .RequirePlatformStaff();

        audit.MapGet("/", ListAsync)
            .NeverCached()
            .WithSummary("The audit log across the platform")
            .WithDescription("Newest first, 50 a page by default, with the filters of the restaurant's view and a tenant: a restaurant's id, or \"platform\" for "
                + "platform-only events. IP address and user agent are shown to platform admins only, not demo admins.")
            .ProducesValidationProblem();
        audit.MapPost("/verify", VerifyAsync)
            .WithSummary("Verify every audit chain now")
            .WithDescription("Runs the nightly check of the main database at once and returns each broken chain with the first entry that fails. Restaurants with a database of their own are checked by its worker. Not for demo admins.")
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<Results<Ok<AuditLogPageResponse>, ValidationProblem>> ListAsync(
        [AsParameters] AuditLogQuery query,
        [FromQuery(Name = "tenant"), Description("A restaurant's id, or \"platform\" for platform-only events; every tenant when left out.")] string? tenant,
        DemoDbContext db,
        UserManager<PlatformUser> users,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var errors = AuditLogPages.Validate(query);
        Guid? tenantId = null;
        if (tenant is not null && tenant != PlatformOnly)
        {
            if (Guid.TryParse(tenant, out var parsed))
            {
                tenantId = parsed;
            }
            else
            {
                errors["tenant"] = ["Give a restaurant's id, or \"platform\" for platform-only events."];
            }
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var entries = db.AuditLog.IgnoreTenantFilter().AsNoTracking();
        var demo = PlatformSession.IsDemo(context.User);
        if (demo)
        {
            var me = Guid.Parse(users.GetUserId(context.User)!);
            entries = entries.Where(entry => (entry.TenantId == null && entry.ActorId == me)
                || db.Tenants.Any(row => row.Id == entry.TenantId && row.IsSeeded));
        }

        if (tenant == PlatformOnly)
        {
            entries = entries.Where(entry => entry.TenantId == null);
        }
        else if (tenantId is { } id)
        {
            entries = entries.Where(entry => entry.TenantId == id);
        }

        var (page, next) = await AuditLogPages.PageAsync(entries, query, showClient: !demo, cancellationToken);
        var ids = page.Where(entry => entry.TenantId is not null).Select(entry => entry.TenantId!.Value).Distinct().ToList();
        var names = ids.Count == 0
            ? []
            : await db.Tenants.AsNoTracking().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return TypedResults.Ok(new AuditLogPageResponse(
            [.. page.Select(entry => entry.TenantId is { } owner && names.TryGetValue(owner, out var name) ? entry with { TenantName = name } : entry)],
            next));
    }

    private static async Task<Results<Ok<AuditVerifyResponse>, ProblemHttpResult>> VerifyAsync(
        AuditChainVerifier verifier, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        if (PlatformSession.IsDemo(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, "Demo admins can't check every restaurant's audit log.");
        }

        var breaks = await verifier.VerifyAllAsync(cancellationToken);
        return TypedResults.Ok(new AuditVerifyResponse(
            time.GetUtcNow(), [.. breaks.Select(found => new AuditChainBreakResponse(found.TenantId, found.Seq, found.Problem))]));
    }
}

/// <summary>The result of checking every audit chain.</summary>
/// <param name="CheckedAt">When the check ran.</param>
/// <param name="Breaks">Each broken chain; empty when every entry checks out.</param>
public sealed record AuditVerifyResponse(DateTimeOffset CheckedAt, IReadOnlyList<AuditChainBreakResponse> Breaks);

/// <summary>A broken audit chain.</summary>
/// <param name="TenantId">The restaurant whose chain broke; <see langword="null"/> for the platform's chain.</param>
/// <param name="Seq">The first entry that fails the check.</param>
/// <param name="Problem">What is wrong with it.</param>
public sealed record AuditChainBreakResponse(Guid? TenantId, long Seq, string Problem);
