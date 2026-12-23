namespace Demo.Api.Support;

/// <summary>An open page asks for this again and again, with nobody there perhaps.</summary>
internal sealed record ReadsByItself;

internal static class ReadsByItselfExtensions
{
    /// <summary>Keeps a page that reads this by itself from holding a support session open past its 15 minutes without use.</summary>
    public static TBuilder ReadsByItself<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new ReadsByItself());
}
