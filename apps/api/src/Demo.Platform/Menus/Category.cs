using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>A section of a menu, such as "Burgers".</summary>
public sealed class Category : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int MaxNameLength = 60;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid MenuId { get; init; }

    public required string Name { get; set; }

    /// <summary>The place in the menu, lowest first.</summary>
    public int SortOrder { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
