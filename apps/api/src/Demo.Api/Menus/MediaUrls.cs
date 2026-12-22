using Demo.Api.Configuration;
using Demo.Platform.Media;
using Demo.Platform.Menus;
using Microsoft.Extensions.Options;

namespace Demo.Api.Menus;

/// <summary>Where browsers get images: <c>media.{base domain}</c>, a host of its own that serves nothing else.</summary>
internal sealed class MediaUrls(IOptions<AppOptions> app)
{
    public MenuImageResponse? Of(MenuImage? image) => image is null ? null : new(
        image.Id,
        new ImageFileResponse(Url(image.Key(ImageRules.SmallSize)), image.SmallWidth, image.SmallHeight),
        new ImageFileResponse(Url(image.Key(ImageRules.LargeSize)), image.LargeWidth, image.LargeHeight));

    private string Url(string key) => $"https://media.{app.Value.BaseDomain}/{key}";
}

/// <summary>A photo for the menu, in two sizes.</summary>
/// <param name="Id">The image's id, to send when saving an item with it.</param>
/// <param name="Small">At most 400 pixels wide and high.</param>
/// <param name="Large">At most 1,600 pixels wide and high.</param>
public sealed record MenuImageResponse(Guid Id, ImageFileResponse Small, ImageFileResponse Large);

/// <summary>One size of an image, as WebP. The file never changes, so it can be cached for good.</summary>
/// <param name="Url">Where to get it.</param>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
public sealed record ImageFileResponse(string Url, int Width, int Height);
