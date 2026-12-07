using Demo.Platform.Tenancy;

namespace Demo.Platform.Access;

/// <summary>A store a member works in, when the member isn't scoped to all stores.</summary>
public sealed class MembershipStore : ITenantOwned
{
    public Guid TenantId { get; init; }

    public Guid MembershipId { get; init; }

    public Guid StoreId { get; init; }
}
