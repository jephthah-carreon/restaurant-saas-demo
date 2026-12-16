using Demo.Api.Access;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Settings;

/// <summary>The restaurant's security settings in the back office: any member reads them; <c>settings.write</c> changes them.</summary>
internal static class SecuritySettingsEndpoints
{
    public const string SharedTenantCode = "settings.shared_tenant";

    private const string NoPermissionReason = "Your role can't change security settings.";
    private const string SomeStoresReason = "Security settings cover every store, and you work in only some of them.";
    private const string SharedTenantReason = "This is a shared demo restaurant, so its security settings can't be changed.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var settings = backoffice.MapGroup("/settings/security")
            .WithTags("Settings")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        settings.MapGet("/", GetAsync)
            .RequireSignedIn()
            .WithSummary("This restaurant's security settings")
            .WithDescription("Whether staff must use MFA, and whether you can change it; when you can't, the reason to show.");
        settings.MapPut("/", PutAsync)
            .RequirePermission(Permissions.Settings.Write)
            .RequireAllStores()
            .WithSummary("Change this restaurant's security settings")
            .WithDescription("Needs settings.write (the Owner, by default) and access to every store. Requiring MFA applies to each member at their next sign-in: members without MFA must set "
                + "it up before doing anything else. Read-only in a shared demo restaurant.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<SecuritySettingsResponse>> GetAsync(
        DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var access = await AccessAsync(db, members, tenant, cancellationToken);
        return TypedResults.Ok(new SecuritySettingsResponse(
            await RequireStaffMfaAsync(db, cancellationToken),
            access == ChangeAccess.Allowed,
            access switch
            {
                ChangeAccess.NoPermission => NoPermissionReason,
                ChangeAccess.SomeStores => SomeStoresReason,
                ChangeAccess.SharedTenant => SharedTenantReason,
                _ => null,
            }));
    }

    private static async Task<Results<Ok<SecuritySettingsResponse>, ProblemHttpResult>> PutAsync(
        SecuritySettingsRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITenantContext tenant,
        CancellationToken cancellationToken)
    {
        switch (await AccessAsync(db, members, tenant, cancellationToken))
        {
            case ChangeAccess.NoPermission:
                return AccessProblems.PermissionDenied(NoPermissionReason);
            case ChangeAccess.SomeStores:
                return AccessProblems.AllStoresRequired();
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
        catch (DbUpdateException exception) when (IsConflict(exception))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Change failed",
                detail: "The settings changed while saving this. Try again.");
        }

        return TypedResults.Ok(new SecuritySettingsResponse(settings.RequireStaffMfa, CanChange: true, ReadOnlyReason: null));
    }

    /// <summary>Another save got there first: a changed row version, or the settings row added twice. Anything else is a fault.</summary>
    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException || exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static async Task<bool> RequireStaffMfaAsync(DemoDbContext db, CancellationToken cancellationToken) =>
        await db.TenantSettings.Select(settings => settings.RequireStaffMfa).SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Whether the member can change the settings: with settings.write, working in every store, and not in a shared demo
    /// restaurant.
    /// </summary>
    private static async Task<ChangeAccess> AccessAsync(
        DemoDbContext db, IMemberAccessProvider members, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (member?.Has(Permissions.Settings.Write) != true)
        {
            return ChangeAccess.NoPermission;
        }

        if (!member.Stores.AllStores)
        {
            return ChangeAccess.SomeStores;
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
        NoPermission,
        SomeStores,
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
