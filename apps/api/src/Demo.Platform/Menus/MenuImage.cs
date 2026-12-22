using System.Globalization;
using Demo.Platform.Data;
using Demo.Platform.Media;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>A photo uploaded for the menu. Its files are in the blob store; a new photo is a new row with new files.</summary>
public sealed class MenuImage : IHasStandardColumns, ITenantOwned
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public required int SmallWidth { get; init; }

    public required int SmallHeight { get; init; }

    public required int LargeWidth { get; init; }

    public required int LargeHeight { get; init; }

    /// <summary>Since when no item shows it; <see langword="null"/> while one does. Its files go a week later.</summary>
    public required DateTime? UnusedSinceUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The blob key of the image with this longest side.</summary>
    public string Key(int size) => string.Create(CultureInfo.InvariantCulture, $"t/{TenantId:N}/menu/{Id:N}-{size}.webp");

    /// <summary>The keys of all its files.</summary>
    public IReadOnlyList<string> Keys() => [Key(ImageRules.SmallSize), Key(ImageRules.LargeSize)];
}
