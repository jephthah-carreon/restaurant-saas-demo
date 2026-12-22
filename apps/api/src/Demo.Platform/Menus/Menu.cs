using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>A tenant's menu. Each tenant has one, <see cref="MainName"/>; menus by time of day or channel come later (D9.3).</summary>
public sealed class Menu : IHasStandardColumns, ITenantOwned
{
    public const string MainName = "Main";

    public const int MaxNameLength = 60;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Unique within the tenant.</summary>
    public required string Name { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
