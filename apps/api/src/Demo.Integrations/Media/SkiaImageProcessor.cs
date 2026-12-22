using Demo.Platform.Media;
using SkiaSharp;

namespace Demo.Integrations.Media;

/// <summary>
/// Reads an upload with SkiaSharp and writes it again as WebP, which leaves its metadata behind. The type and the number
/// of pixels come from the file's header, before anything is decoded.
/// </summary>
internal sealed class SkiaImageProcessor : IImageProcessor, IDisposable
{
    private const int Quality = 80;

    // A 25-megapixel image takes 100 MB while it is decoded.
    private const int AtOnce = 2;

    private readonly SemaphoreSlim _turns = new(AtOnce);

    public async Task<ImageResult> ProcessAsync(ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
    {
        await _turns.WaitAsync(cancellationToken);
        try
        {
            return Process(file.Span);
        }
        finally
        {
            _turns.Release();
        }
    }

    public void Dispose() => _turns.Dispose();

    private static ImageResult Process(ReadOnlySpan<byte> file)
    {
        using var data = SKData.CreateCopy(file);
        using var codec = SKCodec.Create(data);
        if (codec is not { EncodedFormat: SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp })
        {
            return ImageResult.Refused(ImageProblem.WrongType);
        }

        if ((long)codec.Info.Width * codec.Info.Height > ImageRules.MaxPixels)
        {
            return ImageResult.Refused(ImageProblem.TooManyPixels);
        }

        using var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            return ImageResult.Refused(ImageProblem.Damaged);
        }

        bitmap.SetImmutable();
        using var image = SKImage.FromBitmap(bitmap);
        return ImageResult.Done(
            Resize(image, codec.EncodedOrigin, ImageRules.SmallSize),
            Resize(image, codec.EncodedOrigin, ImageRules.LargeSize));
    }

    /// <summary>The image upright, with its longest side at most <paramref name="size"/>.</summary>
    private static WebImage Resize(SKImage image, SKEncodedOrigin origin, int size)
    {
        var turned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var (width, height) = turned ? (image.Height, image.Width) : (image.Width, image.Height);
        var longest = Math.Max(width, height);
        var target = Math.Min(size, longest);
        var info = new SKImageInfo(
            Math.Max(1, width * target / longest), Math.Max(1, height * target / longest), SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());

        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"No {info.Width}x{info.Height} drawing surface.");
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Scale((float)info.Width / width, (float)info.Height / height);
        surface.Canvas.Concat(Upright(origin, image.Width, image.Height));
        surface.Canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var resized = surface.Snapshot();
        using var encoded = resized.Encode(SKEncodedImageFormat.Webp, Quality) ?? throw new InvalidOperationException("The image couldn't be written as WebP.");
        return new WebImage(encoded.ToArray(), info.Width, info.Height);
    }

    /// <summary>What a phone's "this photo was taken sideways" note stands for, which goes with the metadata.</summary>
    private static SKMatrix Upright(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity,
    };
}
