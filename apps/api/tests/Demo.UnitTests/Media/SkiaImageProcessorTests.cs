using System.Buffers.Binary;
using System.Text;
using Demo.Integrations.Media;
using Demo.Platform.Media;
using SkiaSharp;

namespace Demo.UnitTests.Media;

/// <summary>What an upload becomes: two WebP sizes, upright and without metadata (D19.3).</summary>
public sealed class SkiaImageProcessorTests : IDisposable
{
    private readonly SkiaImageProcessor _processor = new();

    public void Dispose() => _processor.Dispose();

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task Every_accepted_type_becomes_webp_in_two_sizes(SKEncodedImageFormat format)
    {
        var result = await ProcessAsync(Encoded(2000, 1000, format));

        result.Problem.ShouldBeNull();
        (result.Small!.Width, result.Small.Height).ShouldBe((400, 200));
        (result.Large!.Width, result.Large.Height).ShouldBe((1600, 800));
        foreach (var image in new[] { result.Small, result.Large })
        {
            using var codec = SKCodec.Create(new MemoryStream(image.Content.ToArray()));
            codec.EncodedFormat.ShouldBe(SKEncodedImageFormat.Webp);
            (codec.Info.Width, codec.Info.Height).ShouldBe((image.Width, image.Height));
        }
    }

    [Theory]
    [InlineData(1000, 2000, 200, 400, 800, 1600)]
    [InlineData(300, 200, 300, 200, 300, 200)]
    [InlineData(1000, 1, 400, 1, 1000, 1)]
    public async Task The_longest_side_is_fitted_and_nothing_is_enlarged(int width, int height, int smallWidth, int smallHeight, int largeWidth, int largeHeight)
    {
        var result = await ProcessAsync(Encoded(width, height, SKEncodedImageFormat.Png));

        (result.Small!.Width, result.Small.Height).ShouldBe((smallWidth, smallHeight));
        (result.Large!.Width, result.Large.Height).ShouldBe((largeWidth, largeHeight));
    }

    // The picture is red at the left and blue at the right as stored. The EXIF orientation says how to show it.
    [Theory]
    [InlineData(1, "red", "blue", false)]
    [InlineData(2, "blue", "red", false)]
    [InlineData(3, "blue", "red", false)]
    [InlineData(4, "red", "blue", false)]
    [InlineData(5, "red", "blue", true)]
    [InlineData(6, "red", "blue", true)]
    [InlineData(7, "blue", "red", true)]
    [InlineData(8, "blue", "red", true)]
    public async Task A_photo_taken_sideways_is_stored_upright_without_its_metadata(int orientation, string first, string last, bool turned)
    {
        var result = await ProcessAsync(WithExif(Encoded(200, 100, SKEncodedImageFormat.Jpeg), orientation));

        var image = result.Large!;
        (image.Width, image.Height).ShouldBe(turned ? (100, 200) : (200, 100));
        using var bitmap = SKBitmap.Decode(image.Content.ToArray());
        Colour(turned ? bitmap.GetPixel(50, 10) : bitmap.GetPixel(10, 50)).ShouldBe(first);
        Colour(turned ? bitmap.GetPixel(50, 190) : bitmap.GetPixel(190, 50)).ShouldBe(last);
        var text = Encoding.Latin1.GetString(image.Content.Span);
        text.ShouldNotContain("EXIF");
        text.ShouldNotContain("SecretCamera");
    }

    [Fact]
    public async Task A_see_through_image_stays_see_through()
    {
        using var bitmap = new SKBitmap(50, 50);
        bitmap.Erase(SKColors.Transparent);

        var result = await ProcessAsync(bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray());

        using var stored = SKBitmap.Decode(result.Large!.Content.ToArray());
        stored.GetPixel(25, 25).Alpha.ShouldBe((byte)0);
    }

    [Fact]
    public async Task Anything_else_is_refused_whatever_it_calls_itself()
    {
        (await ProcessAsync([])).Problem.ShouldBe(ImageProblem.WrongType);
        (await ProcessAsync("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray())).Problem.ShouldBe(ImageProblem.WrongType);
        (await ProcessAsync(Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"))).Problem.ShouldBe(ImageProblem.WrongType);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task A_file_cut_short_is_refused(SKEncodedImageFormat format)
    {
        var whole = Encoded(500, 500, format);

        (await ProcessAsync(whole[..(whole.Length / 2)])).Problem.ShouldBe(ImageProblem.Damaged);
    }

    [Fact]
    public async Task An_image_that_claims_too_many_pixels_is_refused_from_its_header()
    {
        (await ProcessAsync(PngHeader(5000, 5001))).Problem.ShouldBe(ImageProblem.TooManyPixels);
        (await ProcessAsync(PngHeader(60_000, 60_000))).Problem.ShouldBe(ImageProblem.TooManyPixels);

        // Just inside the limit, so it goes on to the pixels, which this file doesn't have.
        (await ProcessAsync(PngHeader(5000, 5000))).Problem.ShouldBe(ImageProblem.Damaged);
    }

    private Task<ImageResult> ProcessAsync(byte[] file) => _processor.ProcessAsync(file, TestContext.Current.CancellationToken);

    private static string Colour(SKColor pixel) => pixel.Red > pixel.Blue ? "red" : "blue";

    private static byte[] Encoded(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, width / 2, height, red);
        }

        return bitmap.Encode(format, 90).ToArray();
    }

    /// <summary>The JPEG with an EXIF segment right after its start marker, as a phone writes one.</summary>
    private static byte[] WithExif(byte[] jpeg, int orientation)
    {
        byte[] make = [.. "SecretCamera"u8, 0];
        const int TagsEnd = 8 + 2 + (2 * 12) + 4;
        List<byte> exif =
        [
            .. "Exif\0\0MM"u8, 0, 42, 0, 0, 0, 8, 0, 2,
            0x01, 0x0F, 0, 2, 0, 0, 0, (byte)make.Length, 0, 0, 0, TagsEnd,
            0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0,
            0, 0, 0, 0,
            .. make,
        ];
        return [.. jpeg[..2], 0xFF, 0xE1, 0, (byte)(exif.Count + 2), .. exif, .. jpeg[2..]];
    }

    /// <summary>A PNG of the given size that ends where its pixels should start.</summary>
    private static byte[] PngHeader(int width, int height)
    {
        var chunk = new byte[17];
        "IHDR"u8.CopyTo(chunk);
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(4), width);
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(8), height);
        (chunk[12], chunk[13]) = (8, 2);
        return [0x89, .. "PNG\r\n"u8, 0x1A, 0x0A, 0, 0, 0, 13, .. chunk, .. Crc(chunk), 0, 0, 0, 100, .. "IDAT"u8];
    }

    private static byte[] Crc(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, ~crc);
        return bytes;
    }
}
