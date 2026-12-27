using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Api.Realtime;
using Demo.Api.Security;
using Demo.Api.Support;
using Demo.Data;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.Auth;

/// <summary>Sign-in, sign-out and "Your sessions" on a tenant host.</summary>
internal static class AuthEndpoints
{

    public static void Map(RouteGroupBuilder auth)
    {
        var endpoints = auth.MapGroup(string.Empty).WithTags("Auth");
        endpoints.MapPost("/sign-in", SignInAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .WithSummary("Sign in to this restaurant")
            .WithDescription("Needs the account's password and a membership in the host's tenant. Every failure gets the same answer, "
                + "and 5 failures in a row lock the account for 15 minutes. An account with MFA gets 202 and the methods it can use: "
                + "send a code to /sign-in/second-factor within 5 minutes, or sign in with a passkey instead.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        endpoints.MapPost("/sign-in/second-factor", SecondFactorAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .WithSummary("Finish signing in with an authenticator code or a recovery code")
            .WithDescription("Needs the password step on this host in the last 5 minutes. Each code works once; wrong codes count "
                + "toward the lockout. Every failure gets the same answer.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        endpoints.MapPost("/passkey/options", PasskeyRequestOptionsAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .WithSummary("Start signing in with a passkey")
            .WithDescription("WebAuthn request options for navigator.credentials.get, for any passkey on the bare domain. Send the result "
                + "to /passkey/sign-in within 5 minutes. Replaces a password step waiting for its second factor in this browser.")
            .NeverCached();
        endpoints.MapPost("/passkey/sign-in", PasskeySignInAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .WithSummary("Sign in to this restaurant with a passkey")
            .WithDescription("A passkey is a complete sign-in on its own: no password and no second factor. Needs a membership in the "
                + "host's tenant. Every failure gets the same answer.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        endpoints.MapPost("/sign-out", SignOutAsync)
            .AllowAnonymousAccess()
            .AllowSupportSession()
            .WithSummary("Sign out this browser");
        endpoints.MapGet("/csrf-token", IssueCsrfToken)
            .AllowAnonymousAccess()
            .WithSummary("Get a token for writes")
            .WithDescription("Sets the __Host-XSRF-TOKEN cookie. Every write sends its value in the X-XSRF-TOKEN header; the token belongs to the signed-in user, so sign-in and sign-out clear it.");

        var sessions = endpoints.MapGroup("/sessions").RequireSignedIn().ProducesProblem(StatusCodes.Status401Unauthorized);
        sessions.MapGet("/", ListSessionsAsync)
            .WithSummary("List your sessions in this restaurant");
        sessions.MapDelete("/{sessionId:guid}", RevokeSessionAsync)
            .WithSummary("Sign out one of your sessions");
        sessions.MapPost("/sign-out-others", SignOutOthersAsync)
            .WithSummary("Sign out everywhere else")
            .WithDescription("Ends your other sessions here at once, and your sessions in other restaurants within 5 minutes.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<SignInResponse>, Accepted<SecondFactorRequiredResponse>, ProblemHttpResult>> SignInAsync(
        SignInRequest request,
        SignInManager<User> signIn,
        SessionStore sessions,
        UnknownAccountPassword unknownAccount,
        FailedAttempts failedAttempts,
        SignInAttemptLock attemptLock,
        DemoDbContext db,
        MfaAccount mfa,
        IOptions<IdentityOptions> identityOptions,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        using var turn = await attemptLock.AcquireAsync(SignInAttemptLock.ForEmail(users.NormalizeEmail(request.Email)), cancellationToken);
        var user = await users.FindByEmailAsync(request.Email);

        // An account also takes its own turn, shared with the second step, and is read again: this request may have
        // loaded it before its turn (the session cookie's stamp check).
        using var accountTurn = user is null ? null : await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(user.Id), cancellationToken);
        if (user is not null)
        {
            await db.Entry(user).ReloadAsync(cancellationToken);
        }

        // These are refused without checking the password; checking a throwaway one and counting a failure for no account
        // keep their timing like a wrong password's.
        if (user is null || user.PasswordHash is null || !await signIn.CanSignInAsync(user) || await users.IsLockedOutAsync(user))
        {
            unknownAccount.Check(request.Password);
            await failedAttempts.CountAsync(Guid.NewGuid(), cancellationToken);
            return SignInFailed();
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await failedAttempts.CountAsync(user.Id, cancellationToken);
            return SignInFailed();
        }

        if (await sessions.FindMembershipAsync(user.Id, cancellationToken) is not { } membershipId)
        {
            return SignInFailed();
        }

        // With MFA on, only the second factor clears the failure count, so a known password can't buy more code guesses.
        if (user.TwoFactorEnabled)
        {
            var pending = PendingSecondFactor(user.Id, tenant.TenantId!.Value, await users.GetSecurityStampAsync(user), identityOptions.Value);
            await context.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, pending);
            return TypedResults.Accepted((string?)null, new SecondFactorRequiredResponse(await mfa.MethodsAsync(user)));
        }

        // Without MFA, a restaurant that requires it gets a session that can only set MFA up, until a method is added.
        await users.ResetAccessFailedCountAsync(user);
        var mfaSetupRequired = await mfa.RequiredByTenantAsync(cancellationToken);
        return TypedResults.Ok(await StartSessionAsync(
            signIn, sessions, user, membershipId, tenant, context, cancellationToken, mfaSetupRequired));
    }

    private static async Task<Results<Ok<SignInResponse>, ProblemHttpResult>> SecondFactorAsync(
        SecondFactorRequest request,
        SignInManager<User> signIn,
        SessionStore sessions,
        AuthenticatorCodes<User> codes,
        FailedAttempts failedAttempts,
        SignInAttemptLock attemptLock,
        IOptions<IdentityOptions> identityOptions,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        var pending = (await context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme)).Principal;
        using var turn = Guid.TryParse(pending?.FindFirstValue(ClaimTypes.Name), out var pendingUserId)
            ? await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(pendingUserId), cancellationToken)
            : null;
        if (pending is null
            || !Guid.TryParse(pending.FindFirstValue(TenantClaimTypes.TenantId), out var pendingTenant)
            || pendingTenant != tenant.TenantId
            || await users.FindByIdAsync(pending.FindFirstValue(ClaimTypes.Name) ?? string.Empty) is not { } user
            || pending.FindFirstValue(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType) != await users.GetSecurityStampAsync(user)
            || !await signIn.CanSignInAsync(user)
            || await users.IsLockedOutAsync(user)
            || await sessions.FindMembershipAsync(user.Id, cancellationToken) is not { } membershipId)
        {
            return SecondFactorFailed();
        }

        var verified = request.Code is { } code
            ? await codes.VerifyAsync(user, code)
            : (await users.RedeemTwoFactorRecoveryCodeAsync(user, request.RecoveryCode!)).Succeeded;
        if (!verified)
        {
            await failedAttempts.CountAsync(user.Id, cancellationToken);
            return SecondFactorFailed();
        }

        await users.ResetAccessFailedCountAsync(user);
        await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        return TypedResults.Ok(await StartSessionAsync(signIn, sessions, user, membershipId, tenant, context, cancellationToken));
    }

    private static async Task<Ok<JsonElement>> PasskeyRequestOptionsAsync(SignInManager<User> signIn) =>
        TypedResults.Ok(PasskeyJson.Parse(await signIn.MakePasskeyRequestOptionsAsync(null)));

    private static async Task<Results<Ok<SignInResponse>, ProblemHttpResult>> PasskeySignInAsync(
        PasskeySignInRequest request,
        SignInManager<User> signIn,
        SessionStore sessions,
        UsedPasskeyChallenges usedChallenges,
        SignInAttemptLock attemptLock,
        DemoDbContext db,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var users = signIn.UserManager;
        if (await PasskeyJson.AssertAsync(signIn, usedChallenges, request.Credential) is not { } assertion)
        {
            return SignInFailed();
        }

        using var turn = await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(assertion.User.Id), cancellationToken);
        await db.Entry(assertion.User).ReloadAsync(cancellationToken);
        if (!await signIn.CanSignInAsync(assertion.User)
            || await users.IsLockedOutAsync(assertion.User)
            || await users.GetPasskeyAsync(assertion.User, assertion.Passkey.CredentialId) is null
            || await sessions.FindMembershipAsync(assertion.User.Id, cancellationToken) is not { } membershipId
            || !(await users.AddOrUpdatePasskeyAsync(assertion.User, assertion.Passkey)).Succeeded)
        {
            return SignInFailed();
        }

        await users.ResetAccessFailedCountAsync(assertion.User);
        return TypedResults.Ok(await StartSessionAsync(signIn, sessions, assertion.User, membershipId, tenant, context, cancellationToken));
    }

    private static async Task<NoContent> SignOutAsync(
        SignInManager<User> signIn, SessionStore sessions, LiveConnections connections, HttpContext context, CancellationToken cancellationToken)
    {
        if (SupportAuthentication.Caller(context.User) is { } support)
        {
            connections.CloseSession(support.SessionId);
            // Leaves the session open for the admin to end from the admin app, and any staff session here as it is.
            await context.SignOutAsync(SupportAuthentication.Scheme);
            CsrfDefences.ClearToken(context);
            return TypedResults.NoContent();
        }

        if (CurrentSession(context.User, signIn) is { } current)
        {
            await sessions.RevokeAsync(current.SessionId, current.UserId, cancellationToken);
        }

        await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await context.SignOutAsync(SupportAuthentication.Scheme);
        CsrfDefences.ClearToken(context);
        return TypedResults.NoContent();
    }

    private static NoContent IssueCsrfToken(IAntiforgery antiforgery, HttpContext context)
    {
        CsrfDefences.IssueToken(antiforgery, context);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<SessionListResponse>> ListSessionsAsync(
        SignInManager<User> signIn, SessionStore sessions, HttpContext context, CancellationToken cancellationToken)
    {
        var current = SignedInSession(context.User, signIn);
        var live = await sessions.ListAsync(current.UserId, cancellationToken);
        if (IsDemoSession(context.User))
        {
            live = [.. live.Where(session => session.Id == current.SessionId)];
        }

        return TypedResults.Ok(new SessionListResponse(live
            .Select(session => new SessionResponse(
                session.Id,
                session.Device,
                ToOffset(session.CreatedAtUtc),
                ToOffset(session.LastSeenAtUtc),
                ToOffset(session.ExpiresAtUtc),
                session.Id == current.SessionId))
            .ToList()));
    }

    private static async Task<Results<NoContent, NotFound>> RevokeSessionAsync(
        Guid sessionId, SignInManager<User> signIn, SessionStore sessions, HttpContext context, CancellationToken cancellationToken)
    {
        var current = SignedInSession(context.User, signIn);
        if ((IsDemoSession(context.User) && sessionId != current.SessionId)
            || !await sessions.RevokeAsync(sessionId, current.UserId, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        if (sessionId == current.SessionId)
        {
            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
            CsrfDefences.ClearToken(context);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SignOutOthersAsync(
        SignInManager<User> signIn, SessionStore sessions, ITenantContext tenant, LiveConnections connections, HttpContext context, CancellationToken cancellationToken)
    {
        var current = SignedInSession(context.User, signIn);
        if (IsDemoSession(context.User))
        {
            return ApiProblems.For(ErrorCatalogue.DemoPersona, "Demo accounts are shared, so they can't sign out other sessions.");
        }

        // This gives the session a new cookie, so one that has ended must not get here before its next 5-minute check.
        if (await signIn.ValidateSecurityStampAsync(context.User) is not { } user)
        {
            return ApiProblems.For(ErrorCatalogue.Unauthenticated);
        }

        if (!(await signIn.UserManager.UpdateSecurityStampAsync(user)).Succeeded)
        {
            return ApiProblems.For(
                ErrorCatalogue.Conflict, "Your account changed while signing out your other sessions. Try again.");
        }

        await sessions.RevokeOthersAsync(current.SessionId, current.UserId, CancellationToken.None);
        await IssueCookieAsync(signIn, user, tenant.TenantId!.Value, current.SessionId);
        connections.CloseUser(tenant.TenantId!.Value, user.Id, current.SessionId);
        return TypedResults.NoContent();
    }

    internal static async Task<SignInResponse> StartSessionAsync(
        SignInManager<User> signIn,
        SessionStore sessions,
        User user,
        Guid membershipId,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken,
        bool mfaSetupRequired = false,
        bool demo = false)
    {
        // A support cookie left in this browser, even one past its end, would otherwise take precedence over the session.
        await context.SignOutAsync(SupportAuthentication.Scheme);
        if (CurrentSession(context.User, signIn) is { } previous)
        {
            await sessions.RevokeAsync(previous.SessionId, previous.UserId, cancellationToken);
        }

        var session = await sessions.StartAsync(
            membershipId,
            DeviceLabel.FromUserAgent(context.Request.Headers.UserAgent),
            demo ? SessionLifetimes.DemoAbsolute : SessionLifetimes.Absolute,
            cancellationToken);
        await IssueCookieAsync(signIn, user, tenant.TenantId!.Value, session.Id, mfaSetupRequired, demo);
        CsrfDefences.ClearToken(context);
        return new SignInResponse(session.Id, ToOffset(session.ExpiresAtUtc), mfaSetupRequired);
    }

    private static ClaimsPrincipal PendingSecondFactor(Guid userId, Guid tenantId, string stamp, IdentityOptions options)
    {
        var identity = new ClaimsIdentity(IdentityConstants.TwoFactorUserIdScheme);
        identity.AddClaim(new Claim(ClaimTypes.Name, userId.ToString()));
        identity.AddClaim(new Claim(TenantClaimTypes.TenantId, tenantId.ToString()));
        identity.AddClaim(new Claim(options.ClaimsIdentity.SecurityStampClaimType, stamp));
        return new ClaimsPrincipal(identity);
    }

    internal static Task IssueCookieAsync(
        SignInManager<User> signIn, User user, Guid tenantId, Guid sessionId, bool mfaSetupRequired = false, bool demo = false) =>
        signIn.SignInWithClaimsAsync(user, new AuthenticationProperties { IsPersistent = true },
        [
            new Claim(TenantClaimTypes.TenantId, tenantId.ToString()),
            new Claim(TenantClaimTypes.SessionId, sessionId.ToString()),
            .. mfaSetupRequired ? [new Claim(TenantClaimTypes.MfaSetup, MfaSetupPolicy.RequiredValue)] : Array.Empty<Claim>(),
            .. demo ? [new Claim(TenantClaimTypes.DemoSession, sessionId.ToString())] : Array.Empty<Claim>(),
        ]);

    private static bool IsDemoSession(ClaimsPrincipal principal) => principal.HasClaim(claim => claim.Type == TenantClaimTypes.DemoSession);

    private static ProblemHttpResult SignInFailed() => ApiProblems.For(
        ErrorCatalogue.SignInFailed, "The email or password is incorrect, or you don't have access to this restaurant.");

    private static ProblemHttpResult SecondFactorFailed() => ApiProblems.For(
        ErrorCatalogue.SecondFactorFailed,
        "The code is incorrect or has expired, or the sign-in timed out. Sign in again if it keeps failing.");

    private static SignedIn SignedInSession(ClaimsPrincipal principal, SignInManager<User> signIn) =>
        CurrentSession(principal, signIn)
        ?? throw new InvalidOperationException("The endpoint requires a signed-in session.");

    private static SignedIn? CurrentSession(ClaimsPrincipal principal, SignInManager<User> signIn) =>
        Guid.TryParse(signIn.UserManager.GetUserId(principal), out var userId)
        && Guid.TryParse(principal.FindFirstValue(TenantClaimTypes.SessionId), out var sessionId)
            ? new SignedIn(userId, sessionId)
            : null;

    private static DateTimeOffset ToOffset(DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));

    private sealed record SignedIn(Guid UserId, Guid SessionId);
}

/// <summary>An email and password to sign in with.</summary>
public sealed record SignInRequest
{
    [Required, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(512)]
    public required string Password { get; init; }
}

/// <summary>A passkey, as navigator.credentials.get returned it.</summary>
public sealed record PasskeySignInRequest
{
    /// <summary>The PublicKeyCredential, serialised with toJSON().</summary>
    public required JsonElement Credential { get; init; }
}

/// <summary>An authenticator code or a recovery code, exactly one of them.</summary>
public sealed record SecondFactorRequest : IValidatableObject
{
    /// <summary>The 6-digit code the authenticator app shows now.</summary>
    [MaxLength(6)]
    public string? Code { get; init; }

    /// <summary>One of the account's recovery codes, such as <c>ABCDE-12345</c>; each works once.</summary>
    [MaxLength(32)]
    public string? RecoveryCode { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if ((Code is null) == (RecoveryCode is null))
        {
            yield return new ValidationResult("Send either code or recoveryCode.", [nameof(Code), nameof(RecoveryCode)]);
        }
    }
}

/// <summary>The password was right; the account has MFA, so a second factor is needed within 5 minutes.</summary>
/// <param name="Methods">The ways this account can give it. <c>passkey</c> means signing in with a passkey instead.</param>
public sealed record SecondFactorRequiredResponse(IReadOnlyList<MfaMethod> Methods);

/// <summary>The session a sign-in started.</summary>
/// <param name="SessionId">The session's id, as "Your sessions" lists it.</param>
/// <param name="ExpiresAt">When the session ends however active it stays; it also ends after 12 hours without use.</param>
/// <param name="MfaSetupRequired">The restaurant requires MFA and the account has none: until it adds a method under /api/auth/mfa, every other endpoint answers 403 <c>auth.mfa_setup_required</c>.</param>
public sealed record SignInResponse(Guid SessionId, DateTimeOffset ExpiresAt, bool MfaSetupRequired);

/// <summary>Your live sessions in this restaurant, most recently active first.</summary>
/// <param name="Sessions">The sessions.</param>
public sealed record SessionListResponse(IReadOnlyList<SessionResponse> Sessions);

/// <summary>One of your sessions.</summary>
/// <param name="Id">The session's id.</param>
/// <param name="Device">The browser and system it was signed in from, such as "Chrome on Windows".</param>
/// <param name="SignedInAt">When it was signed in.</param>
/// <param name="LastActiveAt">When it last made a request, to within a few minutes.</param>
/// <param name="ExpiresAt">When it ends however active it stays.</param>
/// <param name="IsCurrent">Whether it is the session making this request.</param>
public sealed record SessionResponse(
    Guid Id, string Device, DateTimeOffset SignedInAt, DateTimeOffset LastActiveAt, DateTimeOffset ExpiresAt, bool IsCurrent);
