using Demo.Api.Auth;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Access;

/// <summary><c>/api/backoffice/me</c>: what the signed-in member may do here, for the back office's guards (D8.3 (5)).</summary>
internal static class MeEndpoints
{
    public static void Map(RouteGroupBuilder backoffice)
    {
        backoffice.MapGet("/me", GetAsync)
            .WithTags("You")
            .WithSummary("Your permissions and stores in this restaurant")
            .WithDescription("Your effective permissions, your stores and a version that changes whenever either does. "
                + "The API decides every request itself; use this to show or hide what you can do. It can lag a role change by "
                + "up to 30 seconds.")
            .RequireSignedIn()
            .NeverCached()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<Results<Ok<MeResponse>, ProblemHttpResult>> GetAsync(
        IMemberAccessProvider members, CancellationToken cancellationToken)
    {
        if (await members.GetAsync(cancellationToken) is not { } member)
        {
            var error = ErrorCatalogue.PermissionDenied;
            return TypedResults.Problem(
                statusCode: error.Status,
                title: error.Title,
                detail: "You are no longer a member of this restaurant.",
                extensions: new Dictionary<string, object?> { ["code"] = error.Code });
        }

        return TypedResults.Ok(new MeResponse(
            member.MembershipId,
            member.DisplayName,
            new MeRole(member.RoleId, member.RoleName),
            [.. member.Permissions.Order(StringComparer.Ordinal)],
            new MeStores(member.Stores.AllStores, [.. member.Stores.StoreIds.Order()]),
            member.Version));
    }
}

/// <summary>What you may do in this restaurant.</summary>
/// <param name="MembershipId">Your membership here; the audit log names you by it.</param>
/// <param name="DisplayName">Your name in this restaurant.</param>
/// <param name="Role">Your role.</param>
/// <param name="Permissions">Your effective permission keys, sorted.</param>
/// <param name="Stores">The stores you work in.</param>
/// <param name="Version">Changes whenever your role, permissions or stores change.</param>
public sealed record MeResponse(
    Guid MembershipId, string DisplayName, MeRole Role, IReadOnlyList<string> Permissions, MeStores Stores, string Version);

/// <summary>Your role.</summary>
/// <param name="Id">The role's id.</param>
/// <param name="Name">The role's name.</param>
public sealed record MeRole(Guid Id, string Name);

/// <summary>The stores you work in.</summary>
/// <param name="AllStores">Whether you work in every store, including ones added later.</param>
/// <param name="StoreIds">Your stores, when you don't work in all of them.</param>
public sealed record MeStores(bool AllStores, IReadOnlyList<Guid> StoreIds);
