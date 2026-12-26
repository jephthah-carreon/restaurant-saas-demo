using System.Security.Cryptography;
using System.Text;

namespace Demo.Platform.Identity;

/// <summary>
/// One-time MFA recovery codes are kept only as SHA-256 hashes salted with the account id, so a copy of the database
/// holds no working codes and one pass can't crack every account's at once. The codes are random (about 47 bits), so a
/// fast hash is enough; sign-in lockout limits guessing.
/// </summary>
public static class RecoveryCodes
{
    // Identity's alphabet and shape (XXXXX-XXXXX): no 0/O, 1/I/L, so codes read back without mistakes.
    private const string Alphabet = "23456789BCDFGHJKMNPQRTVWXY";

    /// <summary>A new random code such as <c>BCDFG-23456</c>.</summary>
    public static string New()
    {
        var characters = RandomNumberGenerator.GetItems<char>(Alphabet, 10);
        return string.Concat(characters.AsSpan(0, 5), "-", characters.AsSpan(5));
    }

    public static string Hash(Guid userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N") + ":" + Normalise(code))));

    /// <summary>
    /// Whether <paramref name="typed"/> is the code behind <paramref name="hash"/> for this account, compared in constant
    /// time.
    /// </summary>
    public static bool Matches(string hash, Guid userId, string typed)
    {
        ArgumentNullException.ThrowIfNull(hash);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(hash), Encoding.ASCII.GetBytes(Hash(userId, typed)));
    }

    private static string Normalise(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        // Whatever the person left out or put in between, the hash is of the code as it was given out.
        var characters = string.Concat(code.Where(character => character != '-' && !char.IsWhiteSpace(character))).ToUpperInvariant();
        return characters.Length == 10 ? $"{characters[..5]}-{characters[5..]}" : characters;
    }
}
