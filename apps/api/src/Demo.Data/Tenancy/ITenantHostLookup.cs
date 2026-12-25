using System.ComponentModel;

namespace Demo.Data.Tenancy;

/// <summary>Finds the tenant a request's host name belongs to.</summary>
public interface ITenantHostLookup
{
    /// <summary>Returns the active tenant that owns the host, or <see langword="null"/> when none does.</summary>
    /// <remarks>Pass the host as <see cref="Platform.Tenancy.RequestHost"/> normalises it.</remarks>
    ValueTask<HostTenant?> FindTenantAsync(string host, CancellationToken cancellationToken);

    /// <summary>
    /// Drops the tenant's known hosts from this node's cache. A host recently looked up while no tenant owned it stays
    /// cached as unknown for up to thirty seconds.
    /// </summary>
    ValueTask ForgetTenantAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Drops one host from this node's cache, whatever answer it holds.</summary>
    ValueTask ForgetHostAsync(string host, CancellationToken cancellationToken);
}

/// <summary>The tenant a host belongs to.</summary>
/// <param name="Id">The tenant.</param>
/// <param name="IsPrivate">A visitor's own restaurant, which only that visitor's browser may open (D1.2m).</param>
/// <param name="IsReadOnly">A restaurant without a storefront, which takes no orders.</param>
[ImmutableObject(true)]
public sealed record HostTenant(Guid Id, bool IsPrivate, bool IsReadOnly = false);
