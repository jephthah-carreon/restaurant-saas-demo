using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Taxes;

/// <summary>
/// One tax a store charges and files by itself, at one rate from a date on. A new rate is a new row under the same
/// <see cref="Code"/>, so past dates keep the rate they had.
/// </summary>
public sealed class TaxComponent : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MaxCodeLength = 40;

    public const int MaxNameLength = 60;

    public const int MaxSourceUrlLength = 400;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>Which tax this is, the same through all its rates.</summary>
    public required string Code { get; init; }

    /// <summary>What receipts call it.</summary>
    public required string Name { get; set; }

    /// <summary>The rate as a fraction: 0.0825 is 8.25%.</summary>
    public required decimal Rate { get; set; }

    /// <summary>What it taxes.</summary>
    public required IReadOnlyList<TaxCategoryKind> AppliesTo { get; set; }

    /// <summary>The first date it applies, on the store's own calendar.</summary>
    public required DateOnly EffectiveFrom { get; init; }

    /// <summary>The first date it no longer applies; <see langword="null"/> until the tax ends.</summary>
    public DateOnly? EffectiveUntil { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Where the rate comes from.</summary>
    public string? SourceUrl { get; set; }

    /// <summary>When the rate was last compared with its source.</summary>
    public DateOnly? CheckedOn { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The taxes that apply on <paramref name="date"/>, each at its latest rate that has started.</summary>
    public static IReadOnlyList<TaxComponent> InForce(IEnumerable<TaxComponent> components, DateOnly date) =>
    [
        .. components
            .Where(component => component.EffectiveFrom <= date)
            .GroupBy(component => component.Code)
            .Select(rates => rates.MaxBy(rate => rate.EffectiveFrom)!)
            .Where(component => component.EffectiveUntil is not { } until || date < until)
            .OrderBy(component => component.SortOrder).ThenBy(component => component.Code, StringComparer.Ordinal),
    ];
}
