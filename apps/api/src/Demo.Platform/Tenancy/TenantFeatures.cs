namespace Demo.Platform.Tenancy;

/// <summary>The features platform staff can switch off for one tenant. A feature is on until it is switched off.</summary>
public static class TenantFeatures
{
    public const string Devices = "devices";
    public const string PromoCodes = "promo-codes";
    public const string Delivery = "delivery";

    public static IReadOnlyList<string> All { get; } = [Devices, PromoCodes, Delivery];

    /// <summary>Every feature but the given ones, in the catalogue's order.</summary>
    public static IReadOnlyList<string> Except(IEnumerable<string> features) => [.. All.Except(features, StringComparer.Ordinal)];
}
