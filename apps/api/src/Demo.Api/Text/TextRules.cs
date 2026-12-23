namespace Demo.Api.Text;

/// <summary>Patterns for text people type that ends up on tickets, boards and emails: no control characters.</summary>
internal static class TextRules
{
    public const string OneLine = @"[^\x00-\x1F\x7F-\x9F]*";

    public const string OneLineError = "Keep it on one line, without special characters.";

    /// <summary>The same, with line breaks.</summary>
    public const string Lines = @"[^\x00-\x09\x0B\x0C\x0E-\x1F\x7F-\x9F]*";

    public const string LinesError = "Use plain text.";
}
