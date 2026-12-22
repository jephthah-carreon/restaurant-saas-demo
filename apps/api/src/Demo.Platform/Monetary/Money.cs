using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Demo.Platform.Monetary;

/// <summary>An amount in one currency, exact to the cent. Every rounding of an amount happens here (D9.2).</summary>
public sealed record Money
{
    private const int MinorPerMajor = 100;

    /// <summary>The currencies the demo trades in, which all have cents.</summary>
    private static readonly string[] _currencies = ["USD", "AUD", "NZD"];

    /// <summary>An amount with no fraction of a cent; use <see cref="Round"/> for a calculated one.</summary>
    public Money(decimal amount, string currency)
    {
        if (!IsSupported(currency))
        {
            throw new ArgumentException($"'{currency}' is not a supported currency.", nameof(currency));
        }

        var minor = amount * MinorPerMajor;
        if (minor != decimal.Truncate(minor))
        {
            throw new ArgumentException("An amount can't have a fraction of a cent.", nameof(amount));
        }

        Minor = decimal.ToInt64(minor);
        Currency = currency;
    }

    [JsonConstructor]
    private Money(long minor, string currency)
    {
        if (!IsSupported(currency))
        {
            throw new JsonException("The currency is not a supported one.");
        }

        Minor = minor;
        Currency = currency;
    }

    /// <summary>The amount in major units, such as dollars.</summary>
    [JsonIgnore]
    public decimal Amount => (decimal)Minor / MinorPerMajor;

    /// <summary>The amount in minor units, such as cents.</summary>
    [JsonPropertyName("amount")]
    [JsonRequired]
    [JsonInclude]
    public long Minor { get; private init; }

    /// <summary>The ISO 4217 code of the currency.</summary>
    [JsonRequired]
    [JsonInclude]
    public string Currency { get; private init; }

    public static Money operator +(Money left, Money right) => FromMinor(checked(left.Minor + right.SameAs(left).Minor), left.Currency);

    public static Money operator -(Money left, Money right) => FromMinor(checked(left.Minor - right.SameAs(left).Minor), left.Currency);

    public static Money operator *(Money money, int quantity) => FromMinor(checked(money.Minor * quantity), money.Currency);

    public static Money FromMinor(long minor, string currency) => new((decimal)minor / MinorPerMajor, currency);

    public static Money Zero(string currency) => FromMinor(0, currency);

    /// <summary>A calculated amount rounded to the cent, halves away from zero as the tax rules expect (R3).</summary>
    public static Money Round(decimal amount, string currency)
    {
        // A sum of divisions, such as thirds, can end just under the half cent it stands for.
        var withoutNoise = Math.Round(amount, 18, MidpointRounding.AwayFromZero);
        return new(Math.Round(withoutNoise, 2, MidpointRounding.AwayFromZero), currency);
    }

    /// <summary>
    /// Shares the amount in proportion to the weights, so the shares always add up to it. Cents left over after rounding
    /// down go to the largest remainders, and to the earlier share when two are equal.
    /// </summary>
    public IReadOnlyList<Money> Allocate(IReadOnlyList<decimal> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Any(weight => weight < 0))
        {
            throw new ArgumentException("A weight can't be negative.", nameof(weights));
        }

        var parts = WholeNumbers(weights);
        var total = parts.Aggregate(BigInteger.Zero, (sum, part) => sum + part);
        if (total.IsZero)
        {
            return Minor == 0 && weights.Count > 0
                ? [.. weights.Select(_ => this)]
                : throw new ArgumentException("An amount needs at least one weight above zero.", nameof(weights));
        }

        var amount = BigInteger.Abs(Minor);
        var divided = parts.Select(part => BigInteger.DivRem(amount * part, total)).ToArray();
        var shares = divided.Select(share => share.Quotient).ToArray();
        var left = (int)(amount - shares.Aggregate(BigInteger.Zero, (sum, share) => sum + share));
        foreach (var index in Enumerable.Range(0, shares.Length).OrderByDescending(index => divided[index].Remainder).Take(left))
        {
            shares[index]++;
        }

        return [.. shares.Select(share => FromMinor((long)(Minor < 0 ? -share : share), Currency))];
    }

    /// <summary>The weights as whole numbers in the same proportions, because decimal division would lose cents.</summary>
    private static BigInteger[] WholeNumbers(IReadOnlyList<decimal> weights)
    {
        var scale = weights.Select(weight => (int)weight.Scale).DefaultIfEmpty().Max();
        return [.. weights.Select(weight => Mantissa(weight) * BigInteger.Pow(10, scale - weight.Scale))];
    }

    private static BigInteger Mantissa(decimal weight)
    {
        var bits = decimal.GetBits(weight);
        return (((BigInteger)(uint)bits[2]) << 64) | (((BigInteger)(uint)bits[1]) << 32) | (uint)bits[0];
    }

    private static bool IsSupported(string? currency) => _currencies.Contains(currency, StringComparer.Ordinal);

    private Money SameAs(Money other) => Currency == other.Currency
        ? this
        : throw new InvalidOperationException($"Can't mix {other.Currency} and {Currency}.");
}
