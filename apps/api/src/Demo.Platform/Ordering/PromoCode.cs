using System.Text.RegularExpressions;
using Demo.Platform.Data;
using Demo.Platform.Monetary;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Ordering;

/// <summary>
/// A code customers enter at checkout for a percent or an amount off the items of the whole order (D1.10). Its uses are
/// counted from its orders, so one that is cancelled or expires gives its use back.
/// </summary>
public sealed partial class PromoCode : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int MinCodeLength = 3;

    public const int MaxPercent = 99;

    /// <summary>The highest amount off and the highest minimum order, in minor units: more than any cart holds.</summary>
    public const long MaxAmountMinor = 750_00;

    public const int MaxUsesLimit = 100_000;

    /// <summary>How many a restaurant can have at once (D21.2).</summary>
    public const int MaxPerTenant = 20;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>What the customer types, in capitals.</summary>
    public required string Code { get; set; }

    /// <summary>The percent off; <see langword="null"/> when it takes an amount off.</summary>
    public int? Percent { get; set; }

    /// <summary>The amount off; <see langword="null"/> when it takes a percent off.</summary>
    public long? AmountMinor { get; set; }

    /// <summary>The currency of its amounts.</summary>
    public required string Currency { get; set; }

    /// <summary>What the items must come to before the discount.</summary>
    public long? MinimumMinor { get; set; }

    /// <summary>The first day it works, on the store's calendar.</summary>
    public DateOnly? StartsOn { get; set; }

    /// <summary>The last day it works, on the store's calendar.</summary>
    public DateOnly? EndsOn { get; set; }

    /// <summary>How many orders can use it; <see langword="null"/> for any number.</summary>
    public int? MaxUses { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The code as it is kept, however it was typed; <see langword="null"/> when no code can look like that.</summary>
    public static string? Clean(string? text) =>
        text?.Trim().ToUpperInvariant() is { Length: >= MinCodeLength and <= OrderDiscount.MaxCodeLength } code && Shape().IsMatch(code) ? code : null;

    /// <summary>What it takes off the items: never more than they cost.</summary>
    public Money DiscountOn(Money items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var off = Percent is { } percent ? Money.Round(items.Amount * percent / 100, items.Currency) : Money.FromMinor(AmountMinor ?? 0, items.Currency);
        return off.Minor > items.Minor ? items : off;
    }

    [GeneratedRegex("^[A-Z0-9-]+$")]
    private static partial Regex Shape();
}
