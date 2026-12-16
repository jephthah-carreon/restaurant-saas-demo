using Demo.Platform.Access;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;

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
/// refused, and an architecture test fails the build.
/// </summary>
public sealed record EndpointAccess(EndpointAccessKind Kind, string? Permission = null);

public static class EndpointAccessExtensions
{
    /// <summary>Lets in signed-in staff whose role holds the permission; others get 403 <c>permission.denied</c>.</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        if (!PermissionCatalogue.Contains(permission))
        {
            throw new ArgumentException($"'{permission}' is not a permission in the catalogue.", nameof(permission));
        }

        return builder.RequireAuthorization().WithMetadata(new EndpointAccess(EndpointAccessKind.Permission, permission));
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

    /// <summary>Refuses the group's endpoints that declare no access, and checks the declared permission.</summary>
    internal static RouteGroupBuilder EnforceEndpointAccess(this RouteGroupBuilder group)
    {
        group.AddEndpointFilter<EndpointAccessFilter>();
        return group;
    }
}

/// <summary>Enforces each endpoint's <see cref="EndpointAccess"/>, after authentication and the authorization policy.</summary>
internal sealed class EndpointAccessFilter(IMemberAccessProvider members) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var access = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EndpointAccess>();
        switch (access?.Kind)
        {
            case EndpointAccessKind.Anonymous:
            case EndpointAccessKind.SignedIn:
                return await next(context);
            case EndpointAccessKind.Permission:
                var member = await members.GetAsync(context.HttpContext.RequestAborted);
                return member?.Has(access.Permission!) == true ? await next(context) : Denied(access.Permission);
            default:
                return Denied(permission: null);
        }
    }

    private static ProblemHttpResult Denied(string? permission)
    {
        var error = ErrorCatalogue.PermissionDenied;
        return TypedResults.Problem(
            statusCode: error.Status,
            title: error.Title,
            detail: permission is null
                ? "This endpoint declares no access rule, so it is refused."
                : $"Your role doesn't include the {permission} permission.",
            extensions: new Dictionary<string, object?> { ["code"] = error.Code, ["permission"] = permission });
    }
}
