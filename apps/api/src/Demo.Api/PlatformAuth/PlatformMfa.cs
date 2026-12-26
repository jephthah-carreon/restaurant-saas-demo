using System.Security.Claims;
using Demo.Api.Auth;
using Demo.Data;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.PlatformAuth;

/// <summary>
/// A platform account's MFA and the session cookie that records it: sign-in time, when MFA was last given, and whether
/// MFA still has to be set up.
/// </summary>
internal sealed class PlatformMfa(
    SignInManager<PlatformUser> signIn, IUserStore<PlatformUser> store, DemoDbContext db, PlatformAudit audit, TimeProvider timeProvider)
{
    private UserManager<PlatformUser> Users => signIn.UserManager;

    public async Task<IReadOnlyList<MfaMethod>> MethodsAsync(PlatformUser user)
    {
        var methods = new List<MfaMethod>();
        if (await Users.GetAuthenticatorKeyAsync(user) is not null)
        {
            methods.Add(MfaMethod.Authenticator);
        }

        if (await Users.CountRecoveryCodesAsync(user) > 0)
        {
            methods.Add(MfaMethod.RecoveryCode);
        }

        return methods;
    }

    public Task<string?> PendingKeyAsync(PlatformUser user) =>
        Users.GetAuthenticationTokenAsync(user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.PendingKeyName);

    public Task<IdentityResult> SetPendingKeyAsync(PlatformUser user, string key) =>
        Users.SetAuthenticationTokenAsync(user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.PendingKeyName, key);

    /// <summary>
    /// Makes <paramref name="key"/> the active authenticator, turns MFA on with 10 new recovery codes and renews the
    /// security stamp, in one write; the codes, or null when the account changed under the request.
    /// </summary>
    public async Task<IReadOnlyList<string>?> TurnOnAuthenticatorAsync(PlatformUser user, string key, CancellationToken cancellationToken)
    {
        await ((IUserAuthenticatorKeyStore<PlatformUser>)store).SetAuthenticatorKeyAsync(user, key, cancellationToken);
        await ((IUserAuthenticationTokenStore<PlatformUser>)store).RemoveTokenAsync(
            user, AuthenticatorCodes.LoginProvider, AuthenticatorCodes.PendingKeyName, cancellationToken);
        IReadOnlyList<string> codes = [.. Enumerable.Range(0, MfaAccount.RecoveryCodeCount).Select(_ => RecoveryCodes.New())];
        await ((IUserTwoFactorRecoveryCodeStore<PlatformUser>)store).ReplaceCodesAsync(user, codes, cancellationToken);
        user.TwoFactorEnabled = true;
        audit.RecordMfaAdded(user);
        if (!(await Users.UpdateSecurityStampAsync(user)).Succeeded)
        {
            db.ChangeTracker.Clear();
            return null;
        }

        return codes;
    }

    /// <summary>
    /// Records the sign-in, then starts the session, so a sign-in that can't be recorded gives no cookie. The session
    /// is full when MFA was just given, and otherwise can only set MFA up.
    /// </summary>
    public async Task StartSessionAsync(
        PlatformUser user, PlatformSignInMethod method, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var mfaGiven = method is PlatformSignInMethod.Authenticator or PlatformSignInMethod.RecoveryCode;
        await audit.SignedInAsync(user, method, cancellationToken);
        await IssueAsync(user, now, mfaGiven ? now : null, mfaSetupRequired: !mfaGiven);
    }

    /// <summary>Starts a demo admin's session (D1.2m): full, 2 hours long, with step-up always counted as done.</summary>
    public async Task StartDemoSessionAsync(PlatformUser user, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await audit.SignedInAsync(user, PlatformSignInMethod.Demo, cancellationToken);
        await IssueAsync(user, now, now, mfaSetupRequired: false, demo: true);
    }

    /// <summary>Reissues this browser's cookie with MFA given now, keeping its sign-in time.</summary>
    public Task RecordMfaAsync(ClaimsPrincipal current, PlatformUser user) =>
        IssueAsync(user, PlatformSession.SignedInAt(current) ?? timeProvider.GetUtcNow(), timeProvider.GetUtcNow(), mfaSetupRequired: false,
            PlatformSession.IsDemo(current));

    private Task IssueAsync(PlatformUser user, DateTimeOffset signedInAt, DateTimeOffset? mfaAt, bool mfaSetupRequired, bool demo = false) =>
        signIn.SignInWithClaimsAsync(user, new Microsoft.AspNetCore.Authentication.AuthenticationProperties { IsPersistent = true },
        [
            PlatformSession.Time(PlatformClaimTypes.SignedInAt, signedInAt),
            .. mfaAt is { } at ? [PlatformSession.Time(PlatformClaimTypes.MfaAt, at)] : Array.Empty<Claim>(),
            .. mfaSetupRequired ? [new Claim(PlatformClaimTypes.MfaSetup, MfaSetupPolicy.RequiredValue)] : Array.Empty<Claim>(),
            .. demo ? [new Claim(PlatformClaimTypes.Demo, PlatformClaimTypes.DemoValue)] : Array.Empty<Claim>(),
        ]);
}
