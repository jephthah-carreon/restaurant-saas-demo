using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Access;

/// <summary>A named set of permissions that a tenant gives to its members.</summary>
public sealed class Role : IHasStandardColumns, ITenantOwned, IArchivable
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>A role the platform creates in every tenant, which the tenant can't delete.</summary>
    public bool IsSystem { get; init; }

    /// <summary>Which system role this is, unique within the tenant; <see langword="null"/> for a tenant's own role.</summary>
    public string? SystemKey { get; init; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
