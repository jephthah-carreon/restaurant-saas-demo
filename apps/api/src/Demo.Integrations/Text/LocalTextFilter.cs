using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ComputerysProfanityFilter;
using Demo.Platform.Text;

namespace Demo.Integrations.Text;

/// <summary>Patterns for links, contact details and markup, and a local word list. No text leaves the server.</summary>
internal sealed partial class LocalTextFilter : ITextFilter
{
    /// <summary>Refused inside longer words too, where the library matches whole words only.</summary>
    private static readonly string[] _denied = ["fuck"];

    /// <summary>Hangul fillers and the empty braille cell: letters and symbols that show nothing.</summary>
    private const string Blanks = "\u115F\u1160\u2800\u3164\uFFA0";

    private readonly ProfanityList _profanity = new();

    public TextCheck Check(string text)
    {
        var clean = Spaces().Replace(Visible(text), " ").Trim().Normalize();
        // Checked in a form where look-alikes such as full-width letters are the same, but stored as written: that form turns ½ into 1⁄2.
        return new TextCheck(clean, ProblemIn(clean.Normalize(NormalizationForm.FormKC)));
    }

    /// <summary>The text without control, formatting, unassigned and blank characters. White space stays, and half a surrogate pair becomes U+FFFD.</summary>
    private static string Visible(string text) => string.Concat(text.EnumerateRunes().Where(rune => Rune.IsWhiteSpace(rune)
        || (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse)
            && !Blanks.Contains(rune.ToString(), StringComparison.Ordinal))));

    private TextProblem? ProblemIn(string text) =>
        Handle().IsMatch(text) || Phone().IsMatch(DateOrTime().Replace(text, " | ")) ? TextProblem.ContactDetails
        : Link().IsMatch(text) ? TextProblem.Link
        : Markup().IsMatch(text) ? TextProblem.Markup
        : IsBad(text) || IsBad(TrailingDigits().Replace(text, "")) ? TextProblem.BadLanguage
        : null;

    private bool IsBad(string text) =>
        _profanity.DetectAllProfanities(text).Any(match => !Number().IsMatch(text[match.Start..match.End]))
        || _denied.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>An email address or an @handle, but not a price or a time after an @.</summary>
    [GeneratedRegex(@"@[\p{L}_]")]
    private static partial Regex Handle();

    /// <summary>10 digits, as a US or Australian number with its area code has, three of them together: a list of table numbers hasn't.</summary>
    [GeneratedRegex(@"(?=[\d\s().,_/\p{Pd}]*\d{3})(?:\d[\s().,_/\p{Pd}]*){10}")]
    private static partial Regex Phone();

    [GeneratedRegex(@"\b(?:\d{4}-\d\d?-\d\d?|\d\d?/\d\d?/\d{2,4}|\d\d?:\d\d)\b")]
    private static partial Regex DateOrTime();

    /// <summary>Common domain endings only, so a missing space after a full stop isn't a link; any ending when a path follows.</summary>
    [GeneratedRegex(
        @"://|\bwww\.|\b[\w-]+\.(?:com|net|org|info|biz|io|co|me|ly|gg|tv|app|dev|xyz|top|shop|store|site|online|link|club|live|us|uk|au|nz|ca|eu|ru|cn|example)\b|\b[\w-]+\.[a-z]{2,}/\w",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"<[a-z/!?]|\]\s*\(|\*\*|__|~~|`[^`]+`", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Markup();

    /// <summary>A number standing alone or after one letter, as in "45 minutes" and "table A5": the library reads digits as letters and finds a word there.</summary>
    [GeneratedRegex(@"\b\p{L}?\d+\b")]
    private static partial Regex Number();

    /// <summary>Digits that end a word, as in a promo code.</summary>
    [GeneratedRegex(@"(?<=\p{L})\d+\b")]
    private static partial Regex TrailingDigits();
}
