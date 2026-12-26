using System.Globalization;
using System.Security.Claims;
using Demo.Api.DemoSignIn;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformAuth;

/// <summary>
/// Ends a platform session 8 hours after sign-in (a demo admin's after 2) however active it stays, and checks the account's security stamp every
/// 5 minutes, so a sign-out or an MFA change reaches the account's other browsers. The session counts only on the admin
/// host. Answers 401 and 403 instead of redirecting.
/// </summary>
internal sealed class PlatformCookieEvents(
    SignInManager<PlatformUser> signIn, TimeProvider timeProvider, IOptionsSnapshot<DemoOptions> demo) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (!PlatformSignInServiceCollectionExtensions.IsAdminHost(context.HttpContext))
        {
            context.RejectPrincipal();
            return;
        }

        var now = timeProvider.GetUtcNow();
        if (PlatformSession.SignedInAt(context.Principal!) is not { } signedInAt || now - signedInAt >= PlatformSession.Absolute(context.Principal!)
            || (PlatformSession.IsDemo(context.Principal!) && !demo.Value.Enabled))
        {
            await SignOutAsync(context);
            return;
        }

        // Reads may go on for up to 5 minutes after a suspension or a sign-out everywhere; what is written in that time would last.
        var due = now - (context.Properties.IssuedUtc ?? DateTimeOffset.MinValue) >= PlatformAuthentication.StampCheck;
        if (due || !IsRead(context.Request.Method))
        {
            if (await signIn.ValidateSecurityStampAsync(context.Principal) is null)
            {
                await SignOutAsync(context);
                return;
            }

            context.ShouldRenew |= due;
        }
    }

    private static bool IsRead(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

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
}

/// <summary>Reads and writes the times a platform session's principal carries.</summary>
internal static class PlatformSession
{
    public static DateTimeOffset? SignedInAt(ClaimsPrincipal principal) => ReadTime(principal, PlatformClaimTypes.SignedInAt);

    public static DateTimeOffset? MfaAt(ClaimsPrincipal principal) => ReadTime(principal, PlatformClaimTypes.MfaAt);

    public static bool IsDemo(ClaimsPrincipal principal) => principal.HasClaim(PlatformClaimTypes.Demo, PlatformClaimTypes.DemoValue);

    /// <summary>How long after sign-in the session ends: 2 hours for a demo admin (D7.5 (3)), otherwise 8.</summary>
    public static TimeSpan Absolute(ClaimsPrincipal principal) =>
        IsDemo(principal) ? SessionLifetimes.DemoAbsolute : PlatformAuthentication.Absolute;

    public static bool MfaSetupRequired(ClaimsPrincipal principal) => principal.HasClaim(PlatformClaimTypes.MfaSetup, Auth.MfaSetupPolicy.RequiredValue);

    public static Claim Time(string type, DateTimeOffset at) =>
        new(type, at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64);

    private static DateTimeOffset? ReadTime(ClaimsPrincipal principal, string type) =>
        long.TryParse(principal.FindFirstValue(type), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
}
