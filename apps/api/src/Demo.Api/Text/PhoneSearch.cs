namespace Demo.Api.Text;

/// <summary>Searching by a part of a phone number, however it is written.</summary>
internal static class PhoneSearch
{
    /// <summary>Fewer digits than this are in too many phone numbers.</summary>
    private const int MinDigits = 4;

    /// <summary>The digits to look for; null when the text isn't a part of a phone number.</summary>
    public static string? DigitsOf(string search)
    {
        var digits = string.Concat(search.Where(char.IsAsciiDigit));
        return digits.Length >= MinDigits && search.All(letter => char.IsAsciiDigit(letter) || "+-(). ".Contains(letter, StringComparison.Ordinal))
            ? digits
            : null;
    }
}
