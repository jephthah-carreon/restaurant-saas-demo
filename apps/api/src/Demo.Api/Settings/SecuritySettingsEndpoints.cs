using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Settings;

/// <summary>The restaurant's security settings in the back office: any member reads them, only the Owner changes them.</summary>
internal static class SecuritySettingsEndpoints
{
    public const string PermissionDeniedCode = "permission.denied";
    public const string SharedTenantCode = "settings.shared_tenant";

    private const string NotOwnerReason = "Only the Owner can change this.";
    private const string SharedTenantReason = "This is a shared demo restaurant, so its security settings can't be changed.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var settings = backoffice.MapGroup("/settings/security")
            .WithTags("Settings")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        settings.MapGet("/", GetAsync)
            .WithSummary("This restaurant's security settings")
            .WithDescription("Whether staff must use MFA, and whether you can change it; when you can't, the reason to show.");
        settings.MapPut("/", PutAsync)
            .WithSummary("Change this restaurant's security settings")
            .WithDescription("Owner only. Requiring MFA applies to each member at their next sign-in: members without MFA must set "
                + "it up before doing anything else. Read-only in a shared demo restaurant.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<SecuritySettingsResponse>> GetAsync(
        DemoDbContext db, UserManager<User> users, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        var access = await AccessAsync(db, users, tenant, context, cancellationToken);
        return TypedResults.Ok(new SecuritySettingsResponse(
            await RequireStaffMfaAsync(db, cancellationToken),
            access == ChangeAccess.Allowed,
            access switch
            {
                ChangeAccess.NotOwner => NotOwnerReason,
                ChangeAccess.SharedTenant => SharedTenantReason,
                _ => null,
            }));
    }

    private static async Task<Results<Ok<SecuritySettingsResponse>, ProblemHttpResult>> PutAsync(
        SecuritySettingsRequest request,
        DemoDbContext db,
        UserManager<User> users,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        switch (await AccessAsync(db, users, tenant, context, cancellationToken))
        {
            case ChangeAccess.NotOwner:
                return Problem(StatusCodes.Status403Forbidden, "Permission denied", NotOwnerReason, PermissionDeniedCode);
            case ChangeAccess.SharedTenant:
                return Problem(StatusCodes.Status409Conflict, "Shared demo restaurant", SharedTenantReason, SharedTenantCode);
        }

        var settings = await db.TenantSettings.SingleOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new TenantSettings();
            db.TenantSettings.Add(settings);
        }

        settings.RequireStaffMfa = request.RequireStaffMfa;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Change failed",
                detail: "The settings changed while saving this. Try again.");
        }

        return TypedResults.Ok(new SecuritySettingsResponse(settings.RequireStaffMfa, CanChange: true, ReadOnlyReason: null));
    }

    private static async Task<bool> RequireStaffMfaAsync(DemoDbContext db, CancellationToken cancellationToken) =>
        await db.TenantSettings.Select(settings => settings.RequireStaffMfa).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Whether the member can change the settings: only an Owner, and not in a shared demo restaurant.</summary>
    private static async Task<ChangeAccess> AccessAsync(
        DemoDbContext db, UserManager<User> users, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(users.GetUserId(context.User)!);
        var isOwner = await db.Memberships
            .Where(membership => membership.UserId == userId)
            .Join(db.Roles, membership => membership.RoleId, role => role.Id, (_, role) => role.SystemKey)
            .AnyAsync(key => key == SystemRoleKeys.Owner, cancellationToken);
        if (!isOwner)
        {
            return ChangeAccess.NotOwner;
        }

        var isSeeded = await db.Tenants
            .Where(row => row.Id == tenant.TenantId)
            .Select(row => row.IsSeeded)
            .SingleAsync(cancellationToken);
        return isSeeded ? ChangeAccess.SharedTenant : ChangeAccess.Allowed;
    }

    private enum ChangeAccess
    {
        Allowed,
        NotOwner,
        SharedTenant,
    }

    private static ProblemHttpResult Problem(int status, string title, string detail, string code) => TypedResults.Problem(
        statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
}

/// <summary>This restaurant's security settings.</summary>
/// <param name="RequireStaffMfa">Whether every member must use MFA; members without it set it up at their next sign-in.</param>
/// <param name="CanChange">Whether you can change the settings.</param>
/// <param name="ReadOnlyReason">Why you can't, to show next to the settings; null when you can.</param>
public sealed record SecuritySettingsResponse(bool RequireStaffMfa, bool CanChange, string? ReadOnlyReason);

/// <summary>New security settings for this restaurant.</summary>
public sealed record SecuritySettingsRequest
{
    /// <summary>Whether every member must use MFA.</summary>
    public required bool RequireStaffMfa { get; init; }
}
