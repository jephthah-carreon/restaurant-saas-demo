using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Demo.Api.Security;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Auth;

/// <summary>Sign-in, sign-out and "Your sessions" on a tenant host.</summary>
internal static class AuthEndpoints
{
    public const string SignInFailedCode = "auth.sign_in_failed";

    public static void Map(RouteGroupBuilder auth)
    {
        var endpoints = auth.MapGroup(string.Empty).WithTags("Auth");
        endpoints.MapPost("/sign-in", SignInAsync)
            .WithSummary("Sign in to this restaurant")
            .WithDescription("Needs the account's password and a membership in the host's tenant. Every failure gets the same answer.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        endpoints.MapPost("/sign-out", SignOutAsync)
            .WithSummary("Sign out this browser");
        endpoints.MapGet("/csrf-token", IssueCsrfToken)
            .WithSummary("Get a token for writes")
            .WithDescription("Sets the __Host-XSRF-TOKEN cookie. Every write sends its value in the X-XSRF-TOKEN header; the token belongs to the signed-in user, so sign-in and sign-out clear it.");

        var sessions = endpoints.MapGroup("/sessions").RequireAuthorization().ProducesProblem(StatusCodes.Status401Unauthorized);
        sessions.MapGet("/", ListSessionsAsync)
            .WithSummary("List your sessions in this restaurant");
        sessions.MapDelete("/{sessionId:guid}", RevokeSessionAsync)
            .WithSummary("Sign out one of your sessions");
        sessions.MapPost("/sign-out-others", SignOutOthersAsync)
            .WithSummary("Sign out everywhere else")
            .WithDescription("Ends your other sessions here at once, and your sessions in other restaurants within 5 minutes.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<SignInResponse>, ProblemHttpResult>> SignInAsync(
        SignInRequest request,
        SignInManager<User> signIn,
        SessionStore sessions,
        UnknownAccountPassword unknownAccount,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var user = await signIn.UserManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            unknownAccount.Check(request.Password);
            return SignInFailed();
        }

        var password = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: false);

        // Identity answers these without verifying a password; checking one keeps their timing like a wrong password's.
        if (password.IsLockedOut || password.IsNotAllowed || user.PasswordHash is null)
        {
            unknownAccount.Check(request.Password);
        }

        // An account with two-factor sign-in on can't sign in with a password alone.
        if (!password.Succeeded || user.TwoFactorEnabled
            || await sessions.FindMembershipAsync(user.Id, cancellationToken) is not { } membershipId)
        {
            return SignInFailed();
        }

        if (CurrentSession(context.User, signIn) is { } previous)
        {
            await sessions.RevokeAsync(previous.SessionId, previous.UserId, cancellationToken);
        }

        var session = await sessions.StartAsync(
            membershipId, DeviceLabel.FromUserAgent(context.Request.Headers.UserAgent), cancellationToken);
        await IssueCookieAsync(signIn, user, tenant.TenantId!.Value, session.Id);
        CsrfDefences.ClearToken(context);
        return TypedResults.Ok(new SignInResponse(session.Id, ToOffset(session.ExpiresAtUtc)));
    }

    private static async Task<NoContent> SignOutAsync(
        SignInManager<User> signIn, SessionStore sessions, HttpContext context, CancellationToken cancellationToken)
    {
        if (CurrentSession(context.User, signIn) is { } current)
        {
            await sessions.RevokeAsync(current.SessionId, current.UserId, cancellationToken);
        }

        await context.SignOutAsync(IdentityConstants.ApplicationScheme);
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
        if (!await sessions.RevokeAsync(sessionId, current.UserId, cancellationToken))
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

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> SignOutOthersAsync(
        SignInManager<User> signIn, SessionStore sessions, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        var current = SignedInSession(context.User, signIn);
        if (await signIn.UserManager.FindByIdAsync(current.UserId.ToString()) is not { } user)
        {
            return TypedResults.NotFound();
        }

        if (!(await signIn.UserManager.UpdateSecurityStampAsync(user)).Succeeded)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Sign-out failed",
                detail: "Your account changed while signing out your other sessions. Try again.");
        }

        await sessions.RevokeOthersAsync(current.SessionId, current.UserId, cancellationToken);
        await IssueCookieAsync(signIn, user, tenant.TenantId!.Value, current.SessionId);
        return TypedResults.NoContent();
    }

    private static Task IssueCookieAsync(SignInManager<User> signIn, User user, Guid tenantId, Guid sessionId) =>
        signIn.SignInWithClaimsAsync(user, new AuthenticationProperties { IsPersistent = true },
        [
            new Claim(TenantClaimTypes.TenantId, tenantId.ToString()),
            new Claim(TenantClaimTypes.SessionId, sessionId.ToString()),
        ]);

    private static ProblemHttpResult SignInFailed() => TypedResults.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Sign-in failed",
        detail: "The email or password is incorrect, or you don't have access to this restaurant.",
        extensions: new Dictionary<string, object?> { ["code"] = SignInFailedCode });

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

/// <summary>The session a sign-in started.</summary>
/// <param name="SessionId">The session's id, as "Your sessions" lists it.</param>
/// <param name="ExpiresAt">When the session ends however active it stays; it also ends after 12 hours without use.</param>
public sealed record SignInResponse(Guid SessionId, DateTimeOffset ExpiresAt);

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
