using Microsoft.Extensions.Configuration;

namespace Demo.Platform.Security;

/// <summary>
/// Signing keys from configuration: <c>SigningKeys:{purpose}:CurrentKeyId</c> names the key to sign with, and
/// <c>SigningKeys:{purpose}:Keys:{id}</c> holds each key, base64-encoded. Environment variables set them in the
/// containers (<c>SigningKeys__AuditChain__Keys__k1</c>), so the keys never sit in the database or the repository.
/// </summary>
public sealed class ConfiguredSigningKeys(IConfiguration configuration) : ISigningKeyProvider
{
    public const int MinimumLength = 32;

    public SigningKey Current(string purpose)
    {
        var keyId = configuration[$"SigningKeys:{purpose}:CurrentKeyId"];
        if (string.IsNullOrWhiteSpace(keyId))
        {
            throw new SigningKeyMissingException($"SigningKeys:{purpose}:CurrentKeyId isn't set.");
        }

        return Find(purpose, keyId)
            ?? throw new SigningKeyMissingException($"SigningKeys:{purpose}:Keys:{keyId} isn't set.");
    }

    public SigningKey? Find(string purpose, string keyId)
    {
        var encoded = configuration[$"SigningKeys:{purpose}:Keys:{keyId}"];
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return null;
        }

        var secret = Decode(encoded, purpose, keyId);
        return secret.Length < MinimumLength
            ? throw new SigningKeyMissingException(
                $"SigningKeys:{purpose}:Keys:{keyId} is {secret.Length} bytes; it needs at least {MinimumLength}.")
            : new SigningKey(keyId, secret);
    }

    private static byte[] Decode(string encoded, string purpose, string keyId)
    {
        try
        {
            return Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            throw new SigningKeyMissingException($"SigningKeys:{purpose}:Keys:{keyId} isn't base64.");
        }
    }
}
