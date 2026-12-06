namespace Demo.Platform.Tenancy;

/// <summary>The tax market a tenant trades in.</summary>
public enum Market
{
    /// <summary>United States: prices shown before tax.</summary>
    US,

    /// <summary>Australia and New Zealand: GST included in the shown price.</summary>
    AU,
}
