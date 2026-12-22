using System.Security.Cryptography;
using System.Text;

namespace Demo.Api.Devices;

/// <summary>One-time codes a POS terminal or kiosk types to pair: 8 characters with no look-alikes (0/O, 1/I/L).</summary>
internal static class PairingCodes
{
    public const int Length = 8;

    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string New() => new(RandomNumberGenerator.GetItems<char>(Alphabet, Length));

    /// <summary>What the database keeps: the SHA-256 of the code as typed, case ignored.</summary>
    public static byte[] Hash(string code) => SHA256.HashData(Encoding.ASCII.GetBytes(code.Trim().ToUpperInvariant()));
}
