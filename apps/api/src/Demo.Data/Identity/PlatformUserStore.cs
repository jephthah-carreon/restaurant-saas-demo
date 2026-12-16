using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace Demo.Data.Identity;

/// <summary>
/// Identity's store for platform staff accounts, keeping recovery codes as hashes. Platform staff have no claims or
/// external logins, so those type arguments are Identity's defaults and are never read.
/// </summary>
public sealed class PlatformUserStore(DemoDbContext context, IdentityErrorDescriber? describer = null)
    : UserOnlyStore<PlatformUser, DemoDbContext, Guid, IdentityUserClaim<Guid>, IdentityUserLogin<Guid>, PlatformUserToken, PlatformUserPasskey>(
        context, describer)
{
    public override Task ReplaceCodesAsync(PlatformUser user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(recoveryCodes);
        return base.ReplaceCodesAsync(user, HashedRecoveryCodes.Hash(user.Id, recoveryCodes), cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(PlatformUser user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);
        var stored = await GetTokenAsync(
            user, HashedRecoveryCodes.InternalLoginProvider, HashedRecoveryCodes.TokenName, cancellationToken);
        if (HashedRecoveryCodes.Redeem(user.Id, stored, code) is not { } remaining)
        {
            return false;
        }

        await base.ReplaceCodesAsync(user, remaining, cancellationToken);
        return true;
    }
}
