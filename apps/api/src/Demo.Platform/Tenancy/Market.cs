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
}
