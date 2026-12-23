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

    private readonly ProfanityList _profanity = new();

    public TextCheck Check(string text)
    {
        var clean = Spaces().Replace(Invisible().Replace(text.Normalize(NormalizationForm.FormKC), ""), " ").Trim();
        return new TextCheck(clean, ProblemIn(clean));
    }

    private TextProblem? ProblemIn(string text) =>
        Contact().IsMatch(text) ? TextProblem.ContactDetails
        : Link().IsMatch(text) ? TextProblem.Link
        : Markup().IsMatch(text) ? TextProblem.Markup
        : IsBad(text) || IsBad(TrailingDigits().Replace(text, "")) ? TextProblem.BadLanguage
        : null;

    private bool IsBad(string text) =>
        _profanity.DetectAllProfanities(text).Any(match => !WholeNumber().IsMatch(text[match.Start..match.End]))
        || _denied.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>Control and formatting characters, such as zero-width spaces, except the white space that <see cref="Spaces"/> joins.</summary>
    [GeneratedRegex(@"[\p{C}-[\s]]")]
    private static partial Regex Invisible();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>An @ before a word, or at least 9 digits in a row: more than a date or a ticket number, as many as a phone number with its area code.</summary>
    [GeneratedRegex(@"@\w|(?:\d[\s().\-/]*){9}")]
    private static partial Regex Contact();

    [GeneratedRegex(@"://|\bwww\.|\b[\w-]+\.[a-z]{2,}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"<[a-z/!?]|\]\s*\(|\*\*|__|~~|`", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Markup();

    /// <summary>A number standing alone: the library reads digits as letters, so it finds a word in "45 minutes".</summary>
    [GeneratedRegex(@"\b\d+\b")]
    private static partial Regex WholeNumber();

    /// <summary>Digits that end a word, as in a promo code.</summary>
    [GeneratedRegex(@"(?<=\p{L})\d+\b")]
    private static partial Regex TrailingDigits();
}
