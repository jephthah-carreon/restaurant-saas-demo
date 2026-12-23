namespace Demo.Platform.Security;

/// <summary>
/// HMAC keys kept outside the database (D16.1 (2), D22.2 (4)): from configuration on the VPS, a key vault elsewhere.
/// Each purpose has one current key, used to sign, and older keys, kept to verify what they signed.
/// </summary>
public interface ISigningKeyProvider
{
    /// <summary>The key to sign with now.</summary>
    /// <exception cref="SigningKeyMissingException">No current key is configured for <paramref name="purpose"/>.</exception>
    SigningKey Current(string purpose);

    /// <summary>The key with this id, current or retired; <see langword="null"/> when there is none.</summary>
    SigningKey? Find(string purpose, string keyId);
}

/// <summary>A signing key and the id that is stored next to what it signed.</summary>
/// <param name="Id">Short and stable, such as <c>2026-12</c>.</param>
/// <param name="Secret">At least 32 bytes.</param>
public sealed record SigningKey(string Id, ReadOnlyMemory<byte> Secret);

/// <summary>What a key signs; each purpose has its own keys.</summary>
public static class SigningKeyPurposes
{
    public const string AuditChain = "AuditChain";

    /// <summary>The links on table QR codes.</summary>
    public const string TableLinks = "TableLinks";
}

/// <summary>A purpose has no usable current key, so nothing it protects can be written.</summary>
public sealed class SigningKeyMissingException(string message) : Exception(message);
