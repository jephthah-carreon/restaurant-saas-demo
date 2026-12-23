using Demo.Platform.Access;
using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>A table customers can order from by scanning its QR code (D1.12a, D10.3 (8)).</summary>
public sealed class StoreTable : IHasStandardColumns, ITenantOwned, IStoreOwned, IArchivable
{
    /// <summary>As long as an order's table number.</summary>
    public const int MaxNameLength = 20;

    public const int MaxPerStore = 200;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>What the table says, such as 12 or Patio 3.</summary>
    public required string Name { get; set; }

    /// <summary>Which code is on the table now: only a link made for this number works.</summary>
    public int CodeNumber { get; private set; } = 1;

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Ends every link made so far.</summary>
    public void ReplaceCode() => CodeNumber++;
}
