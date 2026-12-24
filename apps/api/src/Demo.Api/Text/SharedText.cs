using Demo.Platform.Text;

namespace Demo.Api.Text;

/// <summary>The rule for free text on the demo's shared restaurants, which other visitors can read (D21.1 (1)): short and without links, contact details, markup or bad language.</summary>
internal static class SharedText
{
    /// <summary>The longest name or reason.</summary>
    public const int MaxLength = 40;

    /// <summary>The longest note on an order.</summary>
    public const int MaxNoteLength = 160;

    /// <summary>Why the rules are there on a shared restaurant.</summary>
    public const string OtherVisitors = "Other visitors can read this, so";

    /// <summary>Why they are there in a visitor's own.</summary>
    public const string Demo = "This is a public demo, so";

    /// <summary>The text to store, or what is wrong with it.</summary>
    public static (string Text, string? Error) Check(
        ITextFilter filter, string text, string what, int maxLength = MaxLength, string reader = OtherVisitors)
    {
        var check = filter.Check(text);
        return (check.Text, check switch
        {
            { Text.Length: 0 } => $"Enter {what} of up to {maxLength} characters.",
            _ when check.Text.Length > maxLength => $"Enter {what} of up to {maxLength} characters.",
            { Problem: TextProblem.Link } => $"{reader} leave out links.",
            { Problem: TextProblem.ContactDetails } => $"{reader} leave out contact details.",
            { Problem: TextProblem.Markup } => $"{reader} use plain text.",
            { Problem: TextProblem.BadLanguage } => $"{reader} mind the language.",
            _ => null,
        });
    }
}
