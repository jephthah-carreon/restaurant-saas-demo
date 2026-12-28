using System.Security.Cryptography;
using Microsoft.Net.Http.Headers;

namespace Demo.Api.Concurrency;

/// <summary>What an update or delete's <c>If-Match</c> header carried.</summary>
internal enum IfMatchKind
{
    /// <summary>No header, or <c>*</c>: the client didn't say which version it changed (428).</summary>
    Missing,

    /// <summary>One strong ETag, decoded to the row version it names.</summary>
    Version,

    /// <summary>Something that isn't one strong ETag of ours: it can't match any version (412).</summary>
    Unmatched,
}

/// <summary>
/// Row versions as strong ETags (D5.2): the <c>rowversion</c> in base64, quoted. Updates and deletes must send the one
/// they read in <c>If-Match</c>.
/// </summary>
internal static class ETags
{
    public static string For(byte[] rowVersion) => $"\"{Convert.ToBase64String(rowVersion)}\"";

    /// <summary>A version for the order of a list, which has no row of its own: the same rows in the same order have the same one.</summary>
    public static byte[] VersionOf(IEnumerable<Guid> order) => SHA256.HashData([.. order.SelectMany(id => id.ToByteArray())])[..8];

    public static (IfMatchKind Kind, byte[] RowVersion) ReadIfMatch(HttpRequest request)
    {
        var values = request.Headers.IfMatch;
        if (values.Count == 0 || values.Any(value => value?.Trim() == "*"))
        {
            return (IfMatchKind.Missing, []);
        }

        if (!EntityTagHeaderValue.TryParseList(values, out var tags) || tags.Count != 1 || tags[0].IsWeak)
        {
            return (IfMatchKind.Unmatched, []);
        }

        var tag = tags[0].Tag.Value!;
        var buffer = new byte[tag.Length];
        return Convert.TryFromBase64String(tag[1..^1], buffer, out var written) && written == 8
            ? (IfMatchKind.Version, buffer[..written])
            : (IfMatchKind.Unmatched, []);
    }
}
