namespace Demo.Platform.Media;

/// <summary>Turns an uploaded file into the images the apps show, or says why it can't be one (D19.3).</summary>
public interface IImageProcessor
{
    Task<ImageResult> ProcessAsync(ReadOnlyMemory<byte> file, CancellationToken cancellationToken);
}

/// <summary>What every image must be.</summary>
public static class ImageRules
{
    public const int MaxBytes = 5 * 1024 * 1024;

    public const int MaxPixels = 25_000_000;

    /// <summary>The longest side of the small image.</summary>
    public const int SmallSize = 400;

    /// <summary>The longest side of the large image.</summary>
    public const int LargeSize = 1600;
}

public enum ImageProblem
{
    /// <summary>Its content is no JPEG, PNG or WebP image.</summary>
    WrongType,
    TooManyPixels,

    /// <summary>It starts as an image but can't be read to its end.</summary>
    Damaged,
}

/// <summary>A WebP image without metadata.</summary>
public sealed record WebImage(ReadOnlyMemory<byte> Content, int Width, int Height);

/// <summary>Both sizes of an image, or what is wrong with the file.</summary>
public sealed record ImageResult
{
    private ImageResult(WebImage? small, WebImage? large, ImageProblem? problem) => (Small, Large, Problem) = (small, large, problem);

    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(false, nameof(Small), nameof(Large))]
    public bool Failed => Problem is not null;

    public WebImage? Small { get; }

    public WebImage? Large { get; }

    public ImageProblem? Problem { get; }

    public static ImageResult Done(WebImage small, WebImage large) => new(small, large, null);

    public static ImageResult Refused(ImageProblem problem) => new(null, null, problem);
}
