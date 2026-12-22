using Demo.Api.Configuration;
using Demo.Platform.Media;
using Demo.Platform.Menus;
using Microsoft.Extensions.Options;

namespace Demo.Api.Menus;

/// <summary>Where browsers get images: <c>media.{base domain}</c>, a host of its own that serves nothing else.</summary>
internal sealed class MediaUrls(IOptions<AppOptions> app)
{
    /// <summary>What an item shows: its own photo in <paramref name="image"/>, or its preset image.</summary>
    public MenuImageResponse? Of(MenuItem item, MenuImage? image) =>
        item.PresetImageKey is { } key ? OfPreset(key) : image is null ? null : Of(image);

    public MenuImageResponse Of(MenuImage image) => new(
        image.Id,
        null,
        new ImageFileResponse(Url(image.Key(ImageRules.SmallSize)), image.SmallWidth, image.SmallHeight),
        new ImageFileResponse(Url(image.Key(ImageRules.LargeSize)), image.LargeWidth, image.LargeHeight));

    public MenuImageResponse OfPreset(string key)
    {
        // A drawing has no pixels of its own, so one file serves both sizes.
        var file = new ImageFileResponse(Url(PresetImage.PathOf(key)), PresetImages.Width, PresetImages.Height);
        return new(null, key, file, file);
    }

    private string Url(string key) => $"https://media.{app.Value.BaseDomain}/{key}";
}

/// <summary>An uploaded photo or a preset image, in two sizes.</summary>
/// <param name="Id">An uploaded photo's id, to send when saving an item with it; null for a preset image.</param>
/// <param name="PresetKey">A preset image's key, to send when saving an item with it; null for an uploaded photo.</param>
/// <param name="Small">The one for lists: an uploaded photo at most 400 pixels wide and high.</param>
/// <param name="Large">The one to look at: an uploaded photo at most 1,600 pixels wide and high.</param>
public sealed record MenuImageResponse(Guid? Id, string? PresetKey, ImageFileResponse Small, ImageFileResponse Large);

/// <summary>One size of an image. The file never changes, so it can be cached for good.</summary>
/// <param name="Url">Where to get it.</param>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
public sealed record ImageFileResponse(string Url, int Width, int Height);
