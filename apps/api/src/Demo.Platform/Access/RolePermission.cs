using System.Diagnostics.CodeAnalysis;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Access;

/// <summary>A permission a role grants, by its key in the code's permission catalogue.</summary>
[SuppressMessage("Naming", "CA1711", Justification = "The agreed table name; not a code access security permission.")]
public sealed class RolePermission : ITenantOwned
{
    public Guid TenantId { get; init; }

    public Guid RoleId { get; init; }

    public required string PermissionKey { get; init; }
}
