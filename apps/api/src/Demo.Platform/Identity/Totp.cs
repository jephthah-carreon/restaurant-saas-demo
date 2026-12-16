using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Demo.Platform.Identity;

/// <summary>
/// Authenticator-app codes (RFC 6238: HMAC-SHA1, 30-second steps, 6 digits). A code is accepted for its own step and one
/// step either side, and only for a step later than the last one accepted, so each code works once (RFC 6238 §5.2).
/// </summary>
public static class Totp
{
    private const int StepSeconds = 30;
    private const int Digits = 6;
    private const int Modulus = 1_000_000;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    [SuppressMessage("Security", "CA5350", Justification = "RFC 6238 authenticator apps use HMAC-SHA1; HMAC-SHA1 is not weakened by SHA-1 collisions.")]
    public static int Compute(ReadOnlySpan<byte> key, long step)
    {
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(key, counter, hash);

        var offset = hash[^1] & 0x0F;
        var truncated = BinaryPrimitives.ReadInt32BigEndian(hash.Slice(offset, sizeof(int))) & 0x7FFF_FFFF;
        return truncated % Modulus;
    }

    /// <summary>The step whose code this is, if it is near <paramref name="now"/> and after <paramref name="lastStep"/>.</summary>
    public static long? MatchStep(ReadOnlySpan<byte> key, string code, DateTimeOffset now, long? lastStep)
    {
        if (!TryParse(code, out var value))
        {
            return null;
        }

        var current = StepAt(now);
        long? match = null;
        for (var step = current - 1; step <= current + 1; step++)
        {
            if (step > (lastStep ?? long.MinValue) && Compute(key, step) == value)
            {
                match ??= step;
            }
        }

        return match;
    }

    /// <summary>Decodes an RFC 4648 Base32 key without padding, in either case, ignoring spaces.</summary>
    public static byte[] DecodeKey(string base32)
    {
        ArgumentNullException.ThrowIfNull(base32);
        var symbols = base32.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        if (symbols.Length == 0)
        {
            throw new FormatException("The key is empty.");
        }

        var bytes = new byte[symbols.Length * 5 / 8];
        int buffer = 0, bits = 0, index = 0;
        foreach (var symbol in symbols)
        {
            var value = Base32Alphabet.IndexOf(symbol, StringComparison.Ordinal);
            if (value < 0)
            {
                throw new FormatException("The key is not Base32.");
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes[index++] = (byte)(buffer >> bits);
                buffer &= (1 << bits) - 1;
            }
        }

        return bytes;
    }

    private static bool TryParse(string code, out int value)
    {
        value = 0;
        if (code is not { Length: Digits })
        {
            return false;
        }

        foreach (var digit in code)
        {
            if (!char.IsAsciiDigit(digit))
            {
                return false;
            }

            value = (value * 10) + (digit - '0');
        }

        return true;
    }
}
