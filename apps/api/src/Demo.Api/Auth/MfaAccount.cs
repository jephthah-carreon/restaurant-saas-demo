using System.Security.Claims;
using Demo.Data;
using Demo.Data.Identity;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// An account's MFA methods. <c>TwoFactorEnabled</c> means "has at least one method"; adding or removing one
/// rotates the security stamp, so the account's other sessions end at their next stamp check.
/// </summary>
internal sealed class MfaAccount(UserManager<User> users, SignInManager<User> signIn, IUserStore<User> store, DemoDbContext db, IAuditWriter audit)
{
    public const int RecoveryCodeCount = 10;
    public const string PendingKeyName = AuthenticatorCodes.PendingKeyName;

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

    /// <summary>The account's authenticator (0 or 1) and passkeys.</summary>
    public async Task<int> MethodCountAsync(User user) =>
        (await users.GetAuthenticatorKeyAsync(user) is null ? 0 : 1) + (await users.GetPasskeysAsync(user)).Count;

    /// <summary>Makes <paramref name="key"/> the active authenticator key and turns MFA on, in one write.</summary>
    public async Task<MethodAdded> TurnOnAuthenticatorAsync(User user, string key, CancellationToken cancellationToken)
    {
        await ((IUserAuthenticatorKeyStore<User>)store).SetAuthenticatorKeyAsync(user, key, cancellationToken);
        await Tokens.RemoveTokenAsync(user, AuthenticatorCodes.LoginProvider, PendingKeyName, cancellationToken);
        return await MethodAddedAsync(user, MfaMethod.Authenticator, cancellationToken);
    }

    /// <summary>Removes the authenticator; when it was the <paramref name="lastMethod"/>, MFA goes off and the recovery codes are voided.</summary>
    public async Task<IdentityResult> TurnOffAuthenticatorAsync(User user, bool lastMethod, CancellationToken cancellationToken)
    {
        await Tokens.RemoveTokenAsync(user, DemoUserStore.InternalLoginProvider, DemoUserStore.AuthenticatorKeyTokenName, cancellationToken);
        await Tokens.RemoveTokenAsync(user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.LastStepName, cancellationToken);
        return await MethodRemovedAsync(user, MfaMethod.Authenticator, lastMethod, cancellationToken);
    }

    /// <summary>Adds the passkey and turns MFA on, in one write.</summary>
    public async Task<MethodAdded> AddPasskeyAsync(User user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
    {
        await WithoutSavingAsync(() => ((IUserPasskeyStore<User>)store).AddOrUpdatePasskeyAsync(user, passkey, cancellationToken));
        return await MethodAddedAsync(user, MfaMethod.Passkey, cancellationToken);
    }

    /// <summary>Removes the passkey; when it was the <paramref name="lastMethod"/>, MFA goes off and the recovery codes are voided.</summary>
    public async Task<IdentityResult> RemovePasskeyAsync(User user, byte[] credentialId, bool lastMethod, CancellationToken cancellationToken)
    {
        await WithoutSavingAsync(() => ((IUserPasskeyStore<User>)store).RemovePasskeyAsync(user, credentialId, cancellationToken));
        return await MethodRemovedAsync(user, MfaMethod.Passkey, lastMethod, cancellationToken);
    }

    /// <summary>10 new recovery codes, voiding the old ones; null when the account changed under the request.</summary>
    public async Task<IReadOnlyList<string>?> NewCodesAsync(User user)
    {
        audit.Record(new AuditIntent("account.recovery_codes_replaced", nameof(User), user.Id.ToString("D")));
        return (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))?.ToList();
    }

    /// <summary>Gives this browser a cookie with the account's new security stamp, so this session outlives the change.</summary>
    public Task ReissueCookieAsync(ClaimsPrincipal current, User user) =>
        AuthEndpoints.IssueCookieAsync(
            signIn,
            user,
            Guid.Parse(current.FindFirstValue(TenantClaimTypes.TenantId)!),
            Guid.Parse(current.FindFirstValue(TenantClaimTypes.SessionId)!));

    private IUserAuthenticationTokenStore<User> Tokens => (IUserAuthenticationTokenStore<User>)store;

    /// <summary>Turns MFA on, with 10 new recovery codes when the account has none left, in the method's write.</summary>
    private async Task<MethodAdded> MethodAddedAsync(User user, MfaMethod method, CancellationToken cancellationToken)
    {
        user.TwoFactorEnabled = true;
        IReadOnlyList<string> codes = await users.CountRecoveryCodesAsync(user) > 0
            ? []
            : [.. Enumerable.Range(0, RecoveryCodeCount).Select(_ => RecoveryCodes.New())];
        if (codes.Count > 0)
        {
            await ((IUserTwoFactorRecoveryCodeStore<User>)store).ReplaceCodesAsync(user, codes, cancellationToken);
        }

        audit.Record(Changed("account.mfa_method_added", user, method));
        var result = await SaveWithNewStampAsync(user);
        return new MethodAdded(result.Succeeded, result.Succeeded ? codes : []);
    }

    private async Task<IdentityResult> MethodRemovedAsync(User user, MfaMethod method, bool lastMethod, CancellationToken cancellationToken)
    {
        if (lastMethod)
        {
            user.TwoFactorEnabled = false;
            await ((IUserTwoFactorRecoveryCodeStore<User>)store).ReplaceCodesAsync(user, [], cancellationToken);
        }

        audit.Record(Changed("account.mfa_method_removed", user, method));
        return await SaveWithNewStampAsync(user);
    }

    private static AuditIntent Changed(string action, User user, MfaMethod method) =>
        new(action, nameof(User), user.Id.ToString("D"), Details: new { Method = method.ToString() });

    /// <summary>Saves the staged method change with the account row and a new security stamp, or none of it.</summary>
    private async Task<IdentityResult> SaveWithNewStampAsync(User user)
    {
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
        {
            db.ChangeTracker.Clear();
        }

        return result;
    }

    /// <summary>Runs a store call that would save on its own, so its change is saved with the account row instead.</summary>
    private async Task WithoutSavingAsync(Func<Task> change)
    {
        var userStore = (DemoUserStore)store;
        userStore.AutoSaveChanges = false;
        try
        {
            await change();
        }
        finally
        {
            userStore.AutoSaveChanges = true;
        }
    }
}

/// <summary>Whether a method was added, and the recovery codes issued with it (none when the account still had some).</summary>
internal sealed record MethodAdded(bool Succeeded, IReadOnlyList<string> RecoveryCodes);
