using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Demo.Platform.Security;
using Demo.Platform.Tenancy;

namespace Demo.Features.Storefront;

/// <summary>
/// The signed token on a table's QR code (D10.3 (8), D16.1 (2)): the signing key's id, then the table's id with 128 bits of
/// an HMAC over the table, its store, its restaurant and its code number. Nothing about it is stored, so the same code can
/// be printed again, and replacing a table's code ends the tokens made before.
/// </summary>
public sealed class TableTokens(ISigningKeyProvider keys)
{
    private const int IdLength = 16;
    private const int SignatureLength = 16;
    private const int MaxKeyIdLength = 20;

    /// <summary>A key's id becomes part of a settings name, so nothing else may stand in it.</summary>
    private static readonly SearchValues<char> _keyIdCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-");

    public string For(StoreTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var key = keys.Current(SigningKeyPurposes.TableLinks);
        return IsKeyId(key.Id)
            ? Sign(table, key)
            : throw new SigningKeyMissingException(
                $"SigningKeys:{SigningKeyPurposes.TableLinks}:CurrentKeyId is '{key.Id}'; it needs 1 to {MaxKeyIdLength} letters, digits or dashes.");
    }

    /// <summary>The table a token names, to look it up by; only <see cref="IsFor"/> says whether the token is good.</summary>
    public static Guid? TableIdOf(string token) => Read(token)?.TableId;

    /// <summary>Whether the token is the one on the table now.</summary>
    public bool IsFor(string token, StoreTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return Read(token) is { } read
            && keys.Find(SigningKeyPurposes.TableLinks, read.KeyId) is { } key
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(table, key)), Encoding.ASCII.GetBytes(token));
    }

    private static bool IsKeyId(ReadOnlySpan<char> text) => text.Length is >= 1 and <= MaxKeyIdLength && !text.ContainsAnyExcept(_keyIdCharacters);

    private static string Sign(StoreTable table, SigningKey key)
    {
        Span<byte> signed = stackalloc byte[(3 * IdLength) + sizeof(int)];
        table.TenantId.TryWriteBytes(signed);
        table.StoreId.TryWriteBytes(signed[IdLength..]);
        table.Id.TryWriteBytes(signed[(2 * IdLength)..]);
        BinaryPrimitives.WriteInt32BigEndian(signed[(3 * IdLength)..], table.CodeNumber);

        Span<byte> token = stackalloc byte[IdLength + SignatureLength];
        table.Id.TryWriteBytes(token);
        HMACSHA256.HashData(key.Secret.Span, signed)[..SignatureLength].CopyTo(token[IdLength..]);
        return $"{key.Id}.{Base64Url.EncodeToString(token)}";
    }

    private static (string KeyId, Guid TableId)? Read(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        var dot = token.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0 || !IsKeyId(token.AsSpan(0, dot)))
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[IdLength + SignatureLength];
        var text = token.AsSpan(dot + 1);
        return text.Length == Base64Url.GetEncodedLength(bytes.Length) && Base64Url.DecodeFromChars(text, bytes, out _, out var written) == OperationStatus.Done && written == bytes.Length
            ? (token[..dot], new Guid(bytes[..IdLength]))
            : null;
    }
}
