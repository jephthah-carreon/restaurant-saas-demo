using Demo.Data.Support;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Demo.Api.Support;

/// <summary>
/// Checks the support session behind the cookie on every request (D1.2k), so an ended, revoked or timed-out session
/// stops at once, and moves its idle limit on at most once a minute, unless a page made the request by itself.
/// Answers 401 and 403 instead of redirecting.
/// </summary>
internal sealed class SupportCookieEvents(ITenantContext tenant, SupportVisits visits, TimeProvider timeProvider) : CookieAuthenticationEvents
{
    private static readonly TimeSpan _seenUpdate = TimeSpan.FromMinutes(1);

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (tenant.TenantId is not { } hostTenant)
        {
            context.RejectPrincipal();
            return;
        }

        var cancellationToken = context.HttpContext.RequestAborted;
        if (SupportAuthentication.Caller(context.Principal!) is not { } caller
            || caller.TenantId != hostTenant
            || await visits.FindLiveAsync(caller.SessionId, cancellationToken) is not { } visit)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(context.Scheme.Name);
            return;
        }

        SupportAuthentication.KeepVisit(context.HttpContext, visit);
        var readsByItself = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<ReadsByItself>() is not null;
        if (!readsByItself && timeProvider.GetUtcNow().UtcDateTime - visit.LastSeenAtUtc >= _seenUpdate)
        {
            await visits.MarkSeenAsync(visit.Id, cancellationToken);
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
}
