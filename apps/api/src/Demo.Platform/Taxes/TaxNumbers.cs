namespace Demo.Platform.Taxes;

/// <summary>The tax numbers that receipts show, by what they are called.</summary>
public static class TaxNumbers
{
    public const string Abn = "ABN";

    public const string NewZealandGst = "GST number";

    /// <summary>
    /// The number as its country writes it, or <see langword="null"/> when it isn't one. Check digits aren't looked at: the
    /// demo's numbers are made up.
    /// </summary>
    public static string? Read(string? label, string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var digits = typed.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        return digits.All(char.IsAsciiDigit)
            ? (label, digits.Length) switch
            {
                (Abn, 11) => $"{digits[..2]} {digits[2..5]} {digits[5..8]} {digits[8..]}",
                (NewZealandGst, 8 or 9) => $"{digits[..^6]}-{digits[^6..^3]}-{digits[^3..]}",
                _ => null,
            }
            : null;
    }

    /// <summary>What to type for it.</summary>
    public static string Format(string label) => label == Abn ? "11 digits, such as 12 345 678 901" : "8 or 9 digits, such as 123-456-789";
}
