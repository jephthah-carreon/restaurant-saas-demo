using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace Demo.Data.Identity;

/// <summary>Identity's user store, keeping MFA recovery codes as hashes (<see cref="RecoveryCodes"/>) instead of plain text.</summary>
public sealed class DemoUserStore(DemoDbContext context, IdentityErrorDescriber? describer = null)
    : UserOnlyStore<User, DemoDbContext, Guid>(context, describer)
{
    /// <summary>The login provider under which Identity keeps an account's authenticator key and recovery codes.</summary>
    public const string InternalLoginProvider = HashedRecoveryCodes.InternalLoginProvider;

    /// <summary>The token holding the active authenticator key.</summary>
    public const string AuthenticatorKeyTokenName = "AuthenticatorKey";

    public override Task ReplaceCodesAsync(User user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(recoveryCodes);
        return base.ReplaceCodesAsync(user, HashedRecoveryCodes.Hash(user.Id, recoveryCodes), cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(User user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);
        var stored = await GetTokenAsync(user, InternalLoginProvider, HashedRecoveryCodes.TokenName, cancellationToken);
        if (HashedRecoveryCodes.Redeem(user.Id, stored, code) is not { } remaining)
        {
            return false;
        }

        await base.ReplaceCodesAsync(user, remaining, cancellationToken);
        return true;
    }
}
