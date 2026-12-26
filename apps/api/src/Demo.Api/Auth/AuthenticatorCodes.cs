using System.Globalization;
using Demo.Data;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// Checks authenticator-app codes for an account and remembers the last step accepted, so each code works once. Two
/// requests racing with the same code both write the account row; the loser's write fails and its code is refused.
/// </summary>
internal sealed class AuthenticatorCodes<TUser>(UserManager<TUser> users, DemoDbContext db, TimeProvider timeProvider)
    where TUser : IdentityUser<Guid>
{
    /// <summary>Checks <paramref name="code"/> against the account's active secret, or <paramref name="key"/> when given.</summary>
    public async Task<bool> VerifyAsync(TUser user, string code, string? key = null)
    {
        key ??= await users.GetAuthenticatorKeyAsync(user);
        if (key is null)
        {
            return false;
        }

        var last = await users.GetAuthenticationTokenAsync(user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.LastStepName);
        long? lastStep = long.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var stored) ? stored : null;
        if (Totp.MatchStep(Totp.DecodeKey(key), code, timeProvider.GetUtcNow(), lastStep) is not { } step)
        {
            return false;
        }

        try
        {
            if ((await users.SetAuthenticationTokenAsync(
                user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.LastStepName, step.ToString(CultureInfo.InvariantCulture))).Succeeded)
            {
                return true;
            }
        }
        catch (DbUpdateException exception) when (exception.IsLostRace() || exception.IsDuplicateKey())
        {
        }

        // The account row changed under this request: drop its unsaved changes so later writes don't replay them, and read
        // the row again so they start from its current version.
        db.ChangeTracker.Clear();
        db.Attach(user);
        await db.Entry(user).ReloadAsync();
        return false;
    }
}

/// <summary>Where <see cref="AuthenticatorCodes{TUser}"/> keeps its tokens, for either kind of account.</summary>
internal static class AuthenticatorCodes
{
    public const string LoginProvider = "[Demo]";
    public const string LastStepName = "AuthenticatorLastStep";
    public const string PendingKeyName = "PendingAuthenticatorKey";
}
