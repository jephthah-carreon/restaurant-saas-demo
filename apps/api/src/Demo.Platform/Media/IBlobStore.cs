namespace Demo.Platform.Media;

/// <summary>Where files that anyone may read are kept, each under a key that is never written twice (D19.3).</summary>
public interface IBlobStore
{
    Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>Deletes the file; one that isn't there is no error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
