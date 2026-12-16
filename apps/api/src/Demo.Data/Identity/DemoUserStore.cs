using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace Demo.Data.Identity;

/// <summary>Identity's user store, keeping MFA recovery codes as hashes (<see cref="RecoveryCodes"/>) instead of plain text.</summary>
public sealed class DemoUserStore(DemoDbContext context, IdentityErrorDescriber? describer = null)
    : UserOnlyStore<User, DemoDbContext, Guid>(context, describer)
{
    /// <summary>The login provider under which Identity keeps an account's authenticator key and recovery codes.</summary>
    public const string InternalLoginProvider = "[AspNetUserStore]";

    /// <summary>The token holding the active authenticator key.</summary>
    public const string AuthenticatorKeyTokenName = "AuthenticatorKey";

    private const string RecoveryCodesTokenName = "RecoveryCodes";

    public override Task ReplaceCodesAsync(User user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(recoveryCodes);
        return base.ReplaceCodesAsync(user, recoveryCodes.Select(code => RecoveryCodes.Hash(user.Id, code)).ToList(), cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(User user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);
        var stored = await GetTokenAsync(user, InternalLoginProvider, RecoveryCodesTokenName, cancellationToken) ?? string.Empty;
        var hashes = stored.Split(';', StringSplitOptions.RemoveEmptyEntries);

        string? used = null;
        foreach (var hash in hashes)
        {
            if (RecoveryCodes.Matches(hash, user.Id, code))
            {
                used ??= hash;
            }
        }

        if (used is null)
        {
            return false;
        }

        await base.ReplaceCodesAsync(user, hashes.Where(hash => hash != used).ToList(), cancellationToken);
        return true;
    }
}
