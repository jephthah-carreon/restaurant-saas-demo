using Demo.Platform.Media;
using Microsoft.Extensions.Options;

namespace Demo.Integrations.Media;

/// <summary>Settings from the <c>Media</c> section.</summary>
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    /// <summary>The folder Caddy serves as <c>media.{base domain}</c>.</summary>
    public string Folder { get; set; } = string.Empty;
}

/// <summary>Blobs as files in a folder that the web server shares (D19.3): for local use and CI.</summary>
internal sealed class LocalBlobStore(IOptions<MediaOptions> options) : IBlobStore
{
    private readonly string _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Value.Folder));

    public async Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Moved into place whole, since a reader may cache what it gets for a year.
        var partial = $"{path}.{Guid.NewGuid():N}.partial";
        try
        {
            await File.WriteAllBytesAsync(partial, content, cancellationToken);
            File.Move(partial, path);
        }
        catch
        {
            File.Delete(partial);
            throw;
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string PathOf(string key)
    {
        var path = Path.GetFullPath(Path.Combine(_root, key));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new ArgumentException($"{key} is outside the media folder.", nameof(key));
    }
}
