namespace Demo.Api.DemoSignIn;

/// <summary>Settings from the <c>Demo</c> configuration section (D7.2).</summary>
public sealed class DemoOptions
{
    public const string SectionName = "Demo";

    /// <summary>Whether demo sign-in is on. Off, every demo endpoint answers 404 and nothing else changes.</summary>
    public bool Enabled { get; set; }
}
