using System.Security.Cryptography;
using System.Text;

namespace Demo.Platform.Identity;

/// <summary>
/// Single-use secrets sent by email: invite and password-reset links (D7.4 (2), (3)). Only the SHA-256 of a token is
/// stored, so a database read doesn't hand out working links.
/// </summary>
public static class AccountTokens
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(7);

    public static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromMinutes(30);

    /// <summary>A new token for a link, with the hash to store.</summary>
    public static (string Token, byte[] Hash) New()
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token));
    }

    public static byte[] Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
