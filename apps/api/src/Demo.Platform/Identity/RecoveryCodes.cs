using System.Security.Cryptography;
using System.Text;

namespace Demo.Platform.Identity;

/// <summary>
/// One-time MFA recovery codes are kept only as SHA-256 hashes, so a copy of the database holds no working codes. The
/// codes are random (about 50 bits), so a fast hash is enough; sign-in lockout limits guessing.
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

    public static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalise(code))));

    /// <summary>Whether <paramref name="typed"/> is the code behind <paramref name="hash"/>, compared in constant time.</summary>
    public static bool Matches(string hash, string typed)
    {
        ArgumentNullException.ThrowIfNull(hash);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(hash), Encoding.ASCII.GetBytes(Hash(typed)));
    }

    private static string Normalise(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant();
    }
}
