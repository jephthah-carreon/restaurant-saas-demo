using System.Security.Claims;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Api.Security;
using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Support;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformAuth;

/// <summary>Sign-in, MFA and step-up for platform staff on the admin host (D1.2c, D7.3 (3)).</summary>
internal static class PlatformAuthEndpoints
{
    private const string Issuer = "Restaurant%20Demo%20Platform";

    public static void Map(RouteGroupBuilder platform)
    {
        var auth = platform.MapGroup("/auth").WithTags("Platform sign-in");
        auth.MapGet("/csrf-token", IssueCsrfToken)
            .AllowAnonymousAccess()
            .WithSummary("Get a token for writes")
            .WithDescription("Sets the __Host-XSRF-TOKEN cookie on the admin host. Every write sends its value in the X-XSRF-TOKEN header; sign-in, step-up and sign-out clear it.");
        auth.MapPost("/sign-in", SignInAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .WithSummary("Sign in as platform staff")
            .WithDescription("Every failure gets the same answer, and 5 failures in a row lock the account for 15 minutes. An account with MFA gets 202 "
                + "and its methods: send a code to /sign-in/second-factor within 5 minutes. An account without MFA gets a session that can "
                + "only set it up (mfaSetupRequired).")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        auth.MapPost("/sign-in/second-factor", SecondFactorAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .WithSummary("Finish signing in with an authenticator code or a recovery code")
            .WithDescription("Needs the password step in this browser in the last 5 minutes. Each code works once; wrong codes count toward the lockout.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        auth.MapPost("/sign-out", SignOutAsync)
            .AllowAnonymousAccess()
            .WithSummary("Sign out")
            .WithDescription("Ends this session and any support session at once, and the account's other platform sessions within 5 minutes.");
        auth.MapGet("/session", Session)
            .RequireSignedIn(PlatformAuthentication.SetupAllowedPolicy)
            .WithSummary("The signed-in platform session")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        auth.MapPost("/step-up", StepUpAsync)
            .RequirePlatformStaff()
            .WithSummary("Confirm it's you with a second factor")
            .WithDescription("Risky actions need MFA in the last 5 minutes (403 auth.step_up_required). A wrong code counts toward the lockout.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        var mfa = auth.MapGroup("/mfa/authenticator")
            .RequireSignedIn(PlatformAuthentication.SetupAllowedPolicy)
            .NeverCached()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        mfa.MapPost("/setup", SetUpAuthenticatorAsync)
            .WithSummary("Start setting up an authenticator app")
            .WithDescription("Returns a new secret, as text and as an otpauth:// link for a QR code. It stays inactive until a code from it is confirmed.")
            .ProducesProblem(StatusCodes.Status409Conflict);
        mfa.MapPost("/confirm", ConfirmAuthenticatorAsync)
            .WithSummary("Turn the authenticator app on with a code from it")
            .WithDescription("Turns MFA on, returns 10 recovery codes (shown only this once) and makes this a full session.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static NoContent IssueCsrfToken(IAntiforgery antiforgery, HttpContext context)
    {
        CsrfDefences.IssueToken(antiforgery, context);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<PlatformSignInResponse>, Accepted<SecondFactorRequiredResponse>, ProblemHttpResult>> SignInAsync(
        SignInRequest request,
        SignInManager<PlatformUser> signIn,
        PlatformMfa mfa,
        UnknownAccountPassword unknownAccount,
        FailedAttempts failedAttempts,
        SignInAttemptLock attemptLock,
        DemoDbContext db,
        IOptions<IdentityOptions> identityOptions,
        PlatformAudit audit,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        using var turn = await attemptLock.AcquireAsync(SignInAttemptLock.ForPlatformEmail(users.NormalizeEmail(request.Email)), cancellationToken);
        var user = await users.FindByEmailAsync(request.Email);
        using var accountTurn = user is null ? null : await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(user.Id), cancellationToken);
        if (user is not null)
        {
            await db.Entry(user).ReloadAsync(cancellationToken);
        }

        if (user is null || user.PasswordHash is null || !await signIn.CanSignInAsync(user) || await users.IsLockedOutAsync(user))
        {
            unknownAccount.Check(request.Password);
            await failedAttempts.CountAsync<PlatformUser>(Guid.NewGuid(), cancellationToken);
            return SignInFailed();
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await failedAttempts.CountAsync<PlatformUser>(user.Id, cancellationToken);
            return SignInFailed();
        }

        CsrfDefences.ClearToken(context);
        if (user.TwoFactorEnabled)
        {
            await audit.EndCurrentSessionAsync(cancellationToken);
            await context.SignOutAsync(PlatformAuthentication.Scheme);
            await context.SignInAsync(
                PlatformAuthentication.SecondFactorScheme,
                PendingSecondFactor(user.Id, await users.GetSecurityStampAsync(user), identityOptions.Value));
            return TypedResults.Accepted((string?)null, new SecondFactorRequiredResponse(await mfa.MethodsAsync(user)));
        }

        await users.ResetAccessFailedCountAsync(user);
        await mfa.StartSessionAsync(user, PlatformSignInMethod.Password, cancellationToken);
        return TypedResults.Ok(new PlatformSignInResponse(MfaSetupRequired: true));
    }

    private static async Task<Results<Ok<PlatformSignInResponse>, ProblemHttpResult>> SecondFactorAsync(
        SecondFactorRequest request,
        SignInManager<PlatformUser> signIn,
        PlatformMfa mfa,
        AuthenticatorCodes<PlatformUser> codes,
        FailedAttempts failedAttempts,
        SignInAttemptLock attemptLock,
        IOptions<IdentityOptions> identityOptions,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        var pending = (await context.AuthenticateAsync(PlatformAuthentication.SecondFactorScheme)).Principal;
        using var turn = Guid.TryParse(pending?.FindFirstValue(ClaimTypes.Name), out var pendingUserId)
            ? await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(pendingUserId), cancellationToken)
            : null;
        if (pending is null
            || await users.FindByIdAsync(pendingUserId.ToString()) is not { } user
            || pending.FindFirstValue(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType) != await users.GetSecurityStampAsync(user)
            || !await signIn.CanSignInAsync(user)
            || await users.IsLockedOutAsync(user))
        {
            return SecondFactorFailed();
        }

        if (!await VerifyAsync(users, codes, user, request))
        {
            await failedAttempts.CountAsync<PlatformUser>(user.Id, cancellationToken);
            return SecondFactorFailed();
        }

        await users.ResetAccessFailedCountAsync(user);
        await context.SignOutAsync(PlatformAuthentication.SecondFactorScheme);
        await mfa.StartSessionAsync(
            user, request.Code is null ? PlatformSignInMethod.RecoveryCode : PlatformSignInMethod.Authenticator, cancellationToken);
        CsrfDefences.ClearToken(context);
        return TypedResults.Ok(new PlatformSignInResponse(MfaSetupRequired: false));
    }

    private const int SignOutAttempts = 3;

    private static async Task<NoContent> SignOutAsync(
        SignInManager<PlatformUser> signIn,
        PlatformAudit audit,
        SupportSessions support,
        DemoDbContext db,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var current = (await context.AuthenticateAsync(PlatformAuthentication.Scheme)).Principal;
        if (current is not null && await signIn.UserManager.GetUserAsync(current) is { } user)
        {
            var supportSessions = support.NotEnded.Where(session => session.PlatformUserId == user.Id);
            var ended = false;
            for (var attempt = 1; !ended && attempt <= SignOutAttempts; attempt++)
            {
                await support.EndAllAsync(supportSessions, SupportSessionEnd.Manual, cancellationToken);
                audit.RecordSignedOut(user);
                ended = (await signIn.UserManager.UpdateSecurityStampAsync(user)).Succeeded;
                if (!ended)
                {
                    // The account or a support session changed in the same moment: start again from what is there now.
                    db.ChangeTracker.Clear();
                    db.Attach(user);
                    await db.Entry(user).ReloadAsync(cancellationToken);
                }
            }

            if (!ended)
            {
                db.ChangeTracker.Clear();
                await audit.SignedOutAsync(user, cancellationToken);
            }
        }

        await context.SignOutAsync(PlatformAuthentication.Scheme);
        await context.SignOutAsync(PlatformAuthentication.SecondFactorScheme);
        CsrfDefences.ClearToken(context);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<PlatformSessionResponse>, UnauthorizedHttpResult>> Session(
        UserManager<PlatformUser> users, HttpContext context)
    {
        if (await users.GetUserAsync(context.User) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        var principal = context.User;
        return TypedResults.Ok(new PlatformSessionResponse(
            user.Email ?? string.Empty,
            user.DisplayName,
            PlatformSession.MfaSetupRequired(principal),
            PlatformSession.SignedInAt(principal)!.Value + PlatformSession.Absolute(principal),
            PlatformSession.MfaAt(principal) + PlatformAuthentication.StepUpWindow,
            PlatformSession.IsDemo(principal)));
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, ProblemHttpResult>> StepUpAsync(
        SecondFactorRequest request,
        SignInManager<PlatformUser> signIn,
        PlatformMfa mfa,
        AuthenticatorCodes<PlatformUser> codes,
        FailedAttempts failedAttempts,
        SignInAttemptLock attemptLock,
        DemoDbContext db,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        // Giving MFA reissues the cookie with a new stamp, so a session that was ended is refused here, not at the next 5-minute check.
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        using var turn = await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(user.Id), cancellationToken);
        // Read again: the attempt before this one may have locked the account or ended its sessions.
        await db.Entry(user).ReloadAsync(cancellationToken);
        if (await signIn.ValidateSecurityStampAsync(context.User) is null)
        {
            return TypedResults.Unauthorized();
        }

        if (await users.IsLockedOutAsync(user))
        {
            return StepUpRefused();
        }

        if (!await VerifyAsync(users, codes, user, request))
        {
            await failedAttempts.CountAsync<PlatformUser>(user.Id, cancellationToken);
            return StepUpRefused();
        }

        await users.ResetAccessFailedCountAsync(user);
        await mfa.RecordMfaAsync(context.User, user);
        CsrfDefences.ClearToken(context);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult StepUpRefused() =>
        ApiProblems.For(ErrorCatalogue.MfaCodeInvalid, "The code is incorrect or has expired.");

    private static async Task<Results<Ok<AuthenticatorSetupResponse>, UnauthorizedHttpResult, ProblemHttpResult>> SetUpAuthenticatorAsync(
        SignInManager<PlatformUser> signIn, PlatformMfa mfa, HttpContext context)
    {
        var users = signIn.UserManager;
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (user.TwoFactorEnabled)
        {
            return ApiProblems.For(ErrorCatalogue.MfaAuthenticatorOn, "This account already has an authenticator app.");
        }

        var key = users.GenerateNewAuthenticatorKey();
        if (!(await mfa.SetPendingKeyAsync(user, key)).Succeeded)
        {
            return AccountChanged();
        }

        return TypedResults.Ok(new AuthenticatorSetupResponse(
            string.Join(' ', key.ToLowerInvariant().Chunk(4).Select(group => new string(group))),
            $"otpauth://totp/{Issuer}:{Uri.EscapeDataString(user.Email ?? string.Empty)}?secret={key}&issuer={Issuer}&digits=6"));
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, UnauthorizedHttpResult, ProblemHttpResult>> ConfirmAuthenticatorAsync(
        ConfirmAuthenticatorRequest request,
        SignInManager<PlatformUser> signIn,
        PlatformMfa mfa,
        AuthenticatorCodes<PlatformUser> codes,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        if (user.TwoFactorEnabled)
        {
            return ApiProblems.For(ErrorCatalogue.MfaAuthenticatorOn, "This account already has an authenticator app.");
        }

        if (await mfa.PendingKeyAsync(user) is not { } key || !await codes.VerifyAsync(user, request.Code, key))
        {
            return ApiProblems.For(ErrorCatalogue.MfaCodeInvalid, "The code doesn't match the authenticator app being set up, or it has expired.");
        }

        if (await mfa.TurnOnAuthenticatorAsync(user, key, cancellationToken) is not { } recoveryCodes)
        {
            return AccountChanged();
        }

        await mfa.RecordMfaAsync(context.User, user);
        return TypedResults.Ok(new RecoveryCodesResponse(recoveryCodes));
    }

    private static async Task<bool> VerifyAsync(
        UserManager<PlatformUser> users, AuthenticatorCodes<PlatformUser> codes, PlatformUser user, SecondFactorRequest request) =>
        request.Code is { } code
            ? await codes.VerifyAsync(user, code)
            : (await users.RedeemTwoFactorRecoveryCodeAsync(user, request.RecoveryCode!)).Succeeded;

    private static ClaimsPrincipal PendingSecondFactor(Guid userId, string stamp, IdentityOptions options)
    {
        var identity = new ClaimsIdentity(PlatformAuthentication.SecondFactorScheme);
        identity.AddClaim(new Claim(ClaimTypes.Name, userId.ToString()));
        identity.AddClaim(new Claim(options.ClaimsIdentity.SecurityStampClaimType, stamp));
        return new ClaimsPrincipal(identity);
    }

    private static ProblemHttpResult SignInFailed() =>
        ApiProblems.For(ErrorCatalogue.SignInFailed, "The email or password is incorrect.");

    private static ProblemHttpResult SecondFactorFailed() => ApiProblems.For(
        ErrorCatalogue.SecondFactorFailed,
        "The code is incorrect or has expired, or the sign-in timed out. Sign in again if it keeps failing.");

    private static ProblemHttpResult AccountChanged() =>
        ApiProblems.For(ErrorCatalogue.Conflict, "Your account changed at the same time. Try again.");
}

/// <summary>A platform session started.</summary>
/// <param name="MfaSetupRequired">The account has no MFA yet: until an authenticator app is confirmed, only MFA setup, the session and sign-out work.</param>
public sealed record PlatformSignInResponse(bool MfaSetupRequired);

/// <summary>The signed-in platform session.</summary>
/// <param name="Email">The account's email.</param>
/// <param name="DisplayName">The name shown for the account.</param>
/// <param name="MfaSetupRequired">Whether MFA must still be set up.</param>
/// <param name="ExpiresAt">When the session ends however active it stays; it also ends after 30 minutes without use.</param>
/// <param name="StepUpUntil">Until when risky actions are allowed without stepping up again; null before MFA is given.</param>
/// <param name="IsDemo">Whether this is a temporary demo admin, who can look around but not create tenants.</param>
public sealed record PlatformSessionResponse(
    string Email, string DisplayName, bool MfaSetupRequired, DateTimeOffset ExpiresAt, DateTimeOffset? StepUpUntil, bool IsDemo);
