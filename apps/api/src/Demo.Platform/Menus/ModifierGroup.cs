using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>A choice a customer makes on an item, such as "Choose a side". Items can share one.</summary>
public sealed class ModifierGroup : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int MaxNameLength = 60;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>What the kitchen calls it; <see langword="null"/> uses <see cref="Name"/>.</summary>
    public string? KitchenName { get; set; }

    /// <summary>The fewest options to choose; above zero makes the group required.</summary>
    public int MinSelections { get; set; }

    /// <summary>The most options to choose; <see langword="null"/> for any number.</summary>
    public int? MaxSelections { get; set; }

    /// <summary>How many choices are free before options add their price.</summary>
    public int FreeSelections { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
