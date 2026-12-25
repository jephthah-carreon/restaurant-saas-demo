using Demo.Platform.Tenancy;

namespace Demo.Api.Tenancy;

/// <summary>Endpoint metadata: the kind of host an endpoint answers on. Elsewhere the request gets 404.</summary>
internal sealed record HostRequirement(HostKind Kind);

/// <summary>Endpoint metadata: customers use the endpoint, so it isn't there for a restaurant that is read-only.</summary>
internal sealed record ServesCustomers;

internal static class HostRequirementExtensions
{
    /// <summary>Lets the group's endpoints answer only on hosts of the given kind.</summary>
    public static RouteGroupBuilder RequireHost(this RouteGroupBuilder group, HostKind kind) =>
        group.WithMetadata(new HostRequirement(kind));

    /// <summary>Marks the group's endpoints as the storefront's: a read-only restaurant has none.</summary>
    public static RouteGroupBuilder ServesCustomers(this RouteGroupBuilder group) => group.WithMetadata(new ServesCustomers());

    /// <summary>
    /// Lets the group's endpoints answer only on a tenant's host, for that tenant, and only to users signed in to it.
    /// </summary>
    public static RouteGroupBuilder RequireTenantHost(this RouteGroupBuilder group)
    {
        group.RequireHost(HostKind.Tenant).AddEndpointFilter<TenantMatchFilter>();
        return group;
    }
}
