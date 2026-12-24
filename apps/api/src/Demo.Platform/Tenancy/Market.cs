namespace Demo.Platform.Tenancy;

/// <summary>The tax market a tenant trades in.</summary>
public enum Market
{
    /// <summary>United States: prices shown before tax.</summary>
    US,

    /// <summary>Australia and New Zealand: GST included in the shown price.</summary>
    AU,
}

public static class Markets
{
    /// <summary>Whether shown prices already hold the tax.</summary>
    public static bool PricesIncludeTax(this Market market) => market == Market.AU;

    /// <summary>The currencies prices and payments can be in (D9.3): the AU market covers Australia and New Zealand.</summary>
    public static IReadOnlyList<string> Currencies(this Market market) => market switch
    {
        Market.US => ["USD"],
        Market.AU => ["AUD", "NZD"],
        _ => throw new ArgumentOutOfRangeException(nameof(market), market, null),
    };
}
