using Demo.Platform.Tenancy;

namespace Demo.Api.Tenancy;

/// <summary>Endpoint metadata: the kind of host an endpoint answers on. Elsewhere the request gets 404.</summary>
internal sealed record HostRequirement(HostKind Kind);

internal static class HostRequirementExtensions
{
    /// <summary>Lets the group's endpoints answer only on hosts of the given kind.</summary>
    public static RouteGroupBuilder RequireHost(this RouteGroupBuilder group, HostKind kind) =>
        group.WithMetadata(new HostRequirement(kind));

    /// <summary>
    /// Lets the group's endpoints answer only on a tenant's host, for that tenant, and only to users signed in to it.
    /// </summary>
    public static RouteGroupBuilder RequireTenantHost(this RouteGroupBuilder group)
    {
        group.RequireHost(HostKind.Tenant).AddEndpointFilter<TenantMatchFilter>();
        return group;
    }
}
