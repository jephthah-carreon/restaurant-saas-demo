namespace Demo.Seed.Volume;

/// <summary>
/// The large restaurant to make instead of the demo's own (D13.1). It is off until <see cref="Orders"/> says how many
/// orders it gets, and the same values always make the same orders.
/// </summary>
public sealed class VolumeOptions
{
    public const string SectionName = "Volume";

    public int Orders { get; set; }

    public int Days { get; set; } = 1096;

    /// <summary>The last day with orders. It is fixed, since each day has orders of its own.</summary>
    public DateOnly LastDay { get; set; } = new(2026, 12, 24);

    public int RandomSeed { get; set; } = 20261224;

    /// <summary>Whether it is in Australia, with the tax inside its prices, instead of the United States.</summary>
    public bool PricesIncludeTax { get; set; }

    public DateOnly FirstDay => LastDay.AddDays(1 - Days);
}
