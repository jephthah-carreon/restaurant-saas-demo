using System.Globalization;

namespace Demo.Platform.Payments;

/// <summary>A day or holiday surcharge while it applies (D10.5).</summary>
/// <param name="Name">What the store calls it.</param>
/// <param name="Percent">What it adds to the items, in percent.</param>
public sealed record StoreSurcharge(string Name, decimal Percent)
{
    /// <summary>What an order and its receipt call it, so the percent stays known when the store changes it.</summary>
    public string LineName => string.Create(CultureInfo.InvariantCulture, $"{Name} ({Percent:0.##}%)");
}
