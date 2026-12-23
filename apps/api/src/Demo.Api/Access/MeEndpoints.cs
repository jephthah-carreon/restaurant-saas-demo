using System.Security.Claims;
using Demo.Api.Auth;
using Demo.Api.Configuration;
using Demo.Api.Support;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Api.Access;

/// <summary><c>/api/backoffice/me</c>: what the signed-in member may do here, for the back office's guards (D8.3 (5)).</summary>
internal static class MeEndpoints
{
    public static void Map(RouteGroupBuilder backoffice)
    {
        backoffice.MapGet("/me", GetAsync)
            .WithTags("You")
            .WithSummary("Your permissions and stores in this restaurant")
            .WithDescription("Your effective permissions, your stores and a version that changes whenever either does, the features this "
                + "restaurant has and, in a demo session, the personas you can switch to; in a support session, the Platform Support set in "
                + "every store and when the session ends. "
                + "The API decides every request itself; use this to show or hide what you can do. It can lag a role change by "
                + "up to 30 seconds.")
            .RequireSignedIn()
            .ReadsByItself()
            .AllowSupportSession()
            .NeverCached()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<Results<Ok<MeResponse>, ProblemHttpResult>> GetAsync(
        IMemberAccessProvider members, DemoDbContext db, SupportVisits visits, ITenantContext tenant, ClaimsPrincipal user,
        IOptions<AppOptions> app, CancellationToken cancellationToken)
    {
        if (await members.GetAsync(cancellationToken) is not { } member)
        {
            return AccessProblems.PermissionDenied("You are no longer a member of this restaurant.");
        }

        var restaurant = await db.Tenants
            .Where(row => row.Id == tenant.TenantId)
            .Select(row => new { row.Name, row.DisabledFeatures })
            .SingleAsync(cancellationToken);
        var stores = await db.Stores
            .OrderBy(store => store.Name).ThenBy(store => store.Id)
            .Select(store => new MeStore(store.Id, store.Name))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new MeResponse(
            member.MembershipId,
            member.DisplayName,
            restaurant.Name,
            new MeRole(member.RoleId, member.RoleName),
            [.. member.Permissions.Order(StringComparer.Ordinal)],
            new MeStores(member.Stores.AllStores, [.. member.Stores.StoreIds.Order()], stores),
            TenantFeatures.Except(restaurant.DisabledFeatures),
            member.Version,
            user.HasClaim(claim => claim.Type == TenantClaimTypes.DemoSession)
                ? await DemoAsync(db, member.MembershipId, cancellationToken)
                : null,
            SupportAuthentication.Caller(user) is { } support ? await SupportAsync(visits, support, app.Value.BaseDomain, cancellationToken) : null));
    }

    private static async Task<MeSupport?> SupportAsync(SupportVisits visits, SupportCaller support, string baseDomain, CancellationToken cancellationToken) =>
        await visits.FindLiveAsync(support.SessionId, cancellationToken) is { } visit
            ? new MeSupport(visit.Id, visit.AdminName, new DateTimeOffset(visit.ExpiresAtUtc, TimeSpan.Zero), ReadOnly: !visit.ChangesAllowed,
                $"https://{RequestHost.PlatformLabel}.{baseDomain}/support?session={visit.Id:D}")
            : null;

    private static async Task<MeDemo?> DemoAsync(DemoDbContext db, Guid membershipId, CancellationToken cancellationToken)
    {
        var personas = await db.Memberships
            .Where(membership => membership.DemoPersonaKey != null)
            .Join(db.Roles, membership => membership.RoleId, role => role.Id,
                (membership, role) => new { membership.Id, Key = membership.DemoPersonaKey!, Role = role.Name })
            .OrderBy(persona => persona.Key)
            .ToListAsync(cancellationToken);
        return personas.Find(persona => persona.Id == membershipId) is { } current
            ? new MeDemo(current.Key, [.. personas.Select(persona => new MePersona(persona.Key, persona.Role))])
            : null;
    }
}

/// <summary>What you may do in this restaurant.</summary>
/// <param name="MembershipId">Your membership here; the audit log names you by it.</param>
/// <param name="DisplayName">Your name in this restaurant.</param>
/// <param name="Restaurant">The restaurant's name.</param>
/// <param name="Role">Your role.</param>
/// <param name="Permissions">Your effective permission keys, sorted.</param>
/// <param name="Stores">The stores you work in.</param>
/// <param name="Features">The features this restaurant has, such as <c>devices</c>.</param>
/// <param name="Version">Changes whenever your role, permissions or stores change.</param>
/// <param name="Demo">The demo persona you are signed in as; null in a real session.</param>
/// <param name="Support">The support session you are in; null for the restaurant's own staff.</param>
public sealed record MeResponse(
    Guid MembershipId,
    string DisplayName,
    string Restaurant,
    MeRole Role,
    IReadOnlyList<string> Permissions,
    MeStores Stores,
    IReadOnlyList<string> Features,
    string Version,
    MeDemo? Demo,
    MeSupport? Support);

/// <summary>The support session this is (D1.2k): platform staff in the restaurant's back office.</summary>
/// <param name="SessionId">The support session.</param>
/// <param name="AdminName">The platform staff member.</param>
/// <param name="EndsAt">When it ends however active it stays; it also ends after 15 minutes without use.</param>
/// <param name="ReadOnly">Whether it can only look.</param>
/// <param name="AdminUrl">The admin app's page for this session, where its admin allows changes or ends it.</param>
public sealed record MeSupport(Guid SessionId, string AdminName, DateTimeOffset EndsAt, bool ReadOnly, string AdminUrl);

/// <summary>Your role.</summary>
/// <param name="Id">The role's id.</param>
/// <param name="Name">The role's name.</param>
public sealed record MeRole(Guid Id, string Name);

/// <summary>The stores you work in.</summary>
/// <param name="AllStores">Whether you work in every store, including ones added later.</param>
/// <param name="StoreIds">Your stores, when you don't work in all of them.</param>
/// <param name="Open">Your stores by name, without archived ones.</param>
public sealed record MeStores(bool AllStores, IReadOnlyList<Guid> StoreIds, IReadOnlyList<MeStore> Open);

/// <summary>A store you work in.</summary>
/// <param name="Id">The store's id.</param>
/// <param name="Name">The store's name.</param>
public sealed record MeStore(Guid Id, string Name);

/// <summary>The demo persona this session belongs to.</summary>
/// <param name="Persona">The persona's key, such as <c>manager</c>.</param>
/// <param name="Personas">Every persona of this restaurant, this one included.</param>
public sealed record MeDemo(string Persona, IReadOnlyList<MePersona> Personas);

/// <summary>A demo persona you can sign in as.</summary>
/// <param name="Key">The key to sign in with.</param>
/// <param name="Role">The persona's role.</param>
public sealed record MePersona(string Key, string Role);
