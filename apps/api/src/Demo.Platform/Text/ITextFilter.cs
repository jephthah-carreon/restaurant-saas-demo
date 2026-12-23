namespace Demo.Platform.Text;

/// <summary>Why a visitor's text can't be shown to other visitors (D21.1).</summary>
public enum TextProblem
{
    Link,

    /// <summary>An email address, an @handle or a phone number.</summary>
    ContactDetails,

    /// <summary>HTML or markdown.</summary>
    Markup,

    BadLanguage,
}

/// <summary>A checked text.</summary>
/// <param name="Text">The text in one Unicode form, trimmed and without invisible characters: the form to store.</param>
/// <param name="Problem">The first problem found, or <see langword="null"/>.</param>
public sealed record TextCheck(string Text, TextProblem? Problem);

/// <summary>Checks free text that other visitors of the demo will see (D21.1, D22.2). Refusing it is up to the caller.</summary>
public interface ITextFilter
{
    TextCheck Check(string text);
}
