using System.Security.Claims;
using Demo.Data;
using Demo.Data.Identity;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// An account's MFA methods. <c>TwoFactorEnabled</c> means "has at least one method"; adding or removing one
/// rotates the security stamp, so the account's other sessions end at their next stamp check.
/// </summary>
internal sealed class MfaAccount(UserManager<User> users, SignInManager<User> signIn, IUserStore<User> store, DemoDbContext db)
{
    public const int RecoveryCodeCount = 10;
    public const string PendingKeyName = "PendingAuthenticatorKey";

    public async Task<IReadOnlyList<MfaMethod>> MethodsAsync(User user)
    {
        var methods = new List<MfaMethod>();
        if (await users.GetAuthenticatorKeyAsync(user) is not null)
        {
            methods.Add(MfaMethod.Authenticator);
        }

        if (await users.CountRecoveryCodesAsync(user) > 0)
        {
            methods.Add(MfaMethod.RecoveryCode);
        }

        if ((await users.GetPasskeysAsync(user)).Count > 0)
        {
            methods.Add(MfaMethod.Passkey);
        }

        return methods;
    }

    /// <summary>Whether the host's tenant requires MFA for all staff.</summary>
    public Task<bool> RequiredByTenantAsync(CancellationToken cancellationToken) =>
        db.TenantSettings.AnyAsync(settings => settings.RequireStaffMfa, cancellationToken);

    public Task<string?> PendingKeyAsync(User user) =>
        users.GetAuthenticationTokenAsync(user, AuthenticatorCodes.LoginProvider, PendingKeyName);

    public Task<IdentityResult> SetPendingKeyAsync(User user, string key) =>
        users.SetAuthenticationTokenAsync(user, AuthenticatorCodes.LoginProvider, PendingKeyName, key);

    /// <summary>Makes <paramref name="key"/> the active authenticator key and turns MFA on, in one write.</summary>
    public async Task<IdentityResult> TurnOnAuthenticatorAsync(User user, string key, CancellationToken cancellationToken)
    {
        await ((IUserAuthenticatorKeyStore<User>)store).SetAuthenticatorKeyAsync(user, key, cancellationToken);
        await Tokens.RemoveTokenAsync(user, AuthenticatorCodes.LoginProvider, PendingKeyName, cancellationToken);
        user.TwoFactorEnabled = true;
        return await users.UpdateSecurityStampAsync(user);
    }

    /// <summary>Removes the authenticator; without a passkey left, MFA goes off and the recovery codes are voided.</summary>
    public async Task<IdentityResult> TurnOffAuthenticatorAsync(User user, CancellationToken cancellationToken)
    {
        await Tokens.RemoveTokenAsync(user, DemoUserStore.InternalLoginProvider, DemoUserStore.AuthenticatorKeyTokenName, cancellationToken);
        await Tokens.RemoveTokenAsync(user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.LastStepName, cancellationToken);
        if ((await users.GetPasskeysAsync(user)).Count == 0)
        {
            user.TwoFactorEnabled = false;
            await ((IUserTwoFactorRecoveryCodeStore<User>)store).ReplaceCodesAsync(user, [], cancellationToken);
        }

        return await users.UpdateSecurityStampAsync(user);
    }

    /// <summary>New recovery codes when the account has none left; otherwise none, and the existing ones stay.</summary>
    public async Task<IReadOnlyList<string>> CodesIfNoneLeftAsync(User user) =>
        await users.CountRecoveryCodesAsync(user) > 0 ? [] : await NewCodesAsync(user) ?? [];

    /// <summary>10 new recovery codes, voiding the old ones; null when the account changed under the request.</summary>
    public async Task<IReadOnlyList<string>?> NewCodesAsync(User user) =>
        (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))?.ToList();

    /// <summary>Gives this browser a cookie with the account's new security stamp, so this session outlives the change.</summary>
    public Task ReissueCookieAsync(ClaimsPrincipal current, User user) =>
        AuthEndpoints.IssueCookieAsync(
            signIn,
            user,
            Guid.Parse(current.FindFirstValue(TenantClaimTypes.TenantId)!),
            Guid.Parse(current.FindFirstValue(TenantClaimTypes.SessionId)!));

    private IUserAuthenticationTokenStore<User> Tokens => (IUserAuthenticationTokenStore<User>)store;
}
