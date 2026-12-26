using System.Security.Claims;
using Demo.Api.DemoSignIn;
using Demo.Api.Tenancy;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.Auth;

/// <summary>
/// Checks the session row behind the cookie on every request, so a revoked or expired session is signed out at once,
/// and the account's security stamp every 5 minutes, so a changed password or "sign out everywhere" reaches every
/// tenant host. Answers 401 and 403 instead of redirecting.
/// </summary>
internal sealed class SessionCookieEvents(
    ITenantContext tenant,
    SessionStore sessions,
    SignInManager<User> signIn,
    TimeProvider timeProvider,
    IOptions<IdentityOptions> identityOptions,
    IOptionsSnapshot<DemoOptions> demo) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal!;
        if (tenant.TenantId is not { } hostTenant)
        {
            // No tenant on this route (health, documents): nothing here may read the session, so don't use it.
            context.RejectPrincipal();
            return;
        }

        if (!TryReadGuid(principal, TenantClaimTypes.TenantId, out var sessionTenant) || sessionTenant != hostTenant)
        {
            // A visitor's restaurant takes over the address of an earlier one, and with it that one's cookies.
            if (HostResolutionMiddleware.IsPrivate(context.HttpContext))
            {
                await SignOutAsync(context);
            }

            // Another tenant's row is invisible here; TenantMatchFilter answers such a session 404.
            return;
        }

        var cancellationToken = context.HttpContext.RequestAborted;
        if ((!demo.Value.Enabled && principal.HasClaim(claim => claim.Type == TenantClaimTypes.DemoSession))
            || !TryReadGuid(principal, TenantClaimTypes.SessionId, out var sessionId)
            || !TryReadGuid(principal, identityOptions.Value.ClaimsIdentity.UserIdClaimType, out var userId)
            || await sessions.FindLastSeenAsync(sessionId, userId, cancellationToken) is not { } lastSeen)
        {
            await SignOutAsync(context);
            return;
        }

        var now = timeProvider.GetUtcNow();
        if (now.UtcDateTime - lastSeen >= SessionLifetimes.LastSeenUpdate)
        {
            await sessions.MarkSeenAsync(sessionId, cancellationToken);
        }

        if (now - (context.Properties.IssuedUtc ?? DateTimeOffset.MinValue) >= SessionLifetimes.StampCheck)
        {
            if (await signIn.ValidateSecurityStampAsync(principal) is null)
            {
                await sessions.RevokeAsync(sessionId, userId, cancellationToken);
                await SignOutAsync(context);
                return;
            }

            // Reissuing the cookie restarts the 5 minutes until the next stamp check.
            context.ShouldRenew = true;
        }
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    private static async Task SignOutAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
    }

    private static bool TryReadGuid(ClaimsPrincipal principal, string claimType, out Guid value) =>
        Guid.TryParse(principal.FindFirstValue(claimType), out value);
}
