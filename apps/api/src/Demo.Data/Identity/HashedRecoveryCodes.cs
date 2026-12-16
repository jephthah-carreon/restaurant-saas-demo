using Demo.Platform.Identity;

namespace Demo.Data.Identity;

/// <summary>Identity's recovery-code token kept as hashes (<see cref="RecoveryCodes"/>), for both kinds of account.</summary>
internal static class HashedRecoveryCodes
{
    /// <summary>The login provider under which Identity keeps an account's authenticator key and recovery codes.</summary>
    public const string InternalLoginProvider = "[AspNetUserStore]";

    public const string TokenName = "RecoveryCodes";

    public static List<string> Hash(Guid userId, IEnumerable<string> recoveryCodes) =>
        recoveryCodes.Select(code => RecoveryCodes.Hash(userId, code)).ToList();

    /// <summary>The hashes left once <paramref name="code"/> is used; null when it matches none.</summary>
    public static List<string>? Redeem(Guid userId, string? stored, string code)
    {
        var hashes = (stored ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries);
        string? used = null;
        foreach (var hash in hashes)
        {
            if (RecoveryCodes.Matches(hash, userId, code))
            {
                used ??= hash;
            }
        }

        return used is null ? null : hashes.Where(hash => hash != used).ToList();
    }
}
