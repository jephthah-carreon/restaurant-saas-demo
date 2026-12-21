using System.Diagnostics;
using Demo.Api.Access;
using Demo.Api.PlatformAuth;
using Demo.Api.Support;
using Demo.Data;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Audit;

/// <summary>
/// Sets each request's audit context once, after authentication (D5.5 (8)): the signed-in staff member with their
/// name at the time (as cached with their access, so a rename shows within 30 seconds) and, on a demo persona's
/// session, that session's id (D7.2 (1)); on the admin host, the signed-in platform staff member as they are named now
/// (D1.2l); on a support session, the platform staff member and the session (D1.2k); or an anonymous caller; with the IP address, user agent and trace id.
/// </summary>
internal sealed class AuditContextMiddleware(RequestDelegate next)
{
    private const int UserAgentLength = 512;

    public async Task InvokeAsync(
        HttpContext context, AuditContextHolder audit, IMemberAccessProvider members, ITenantContext tenant, UserManager<User> users,
        DemoDbContext db)
    {
        audit.Use(PlatformSignInServiceCollectionExtensions.IsAdminHost(context)
            ? await PlatformContextForAsync(context, users, db)
            : await ContextForAsync(context, members, tenant, users));
        await next(context);
    }

    private static async Task<AuditContext> PlatformContextForAsync(HttpContext context, UserManager<User> users, DemoDbContext db)
    {
        var anonymous = Anonymous(context, userId: null);
        if (!Guid.TryParse(users.GetUserId(context.User), out var accountId))
        {
            return anonymous;
        }

        var account = await db.Set<PlatformUser>().FindAsync([accountId], context.RequestAborted);
        return account is null ? anonymous : PlatformAudit.Actor(anonymous, accountId, account.DisplayName);
    }

    private static AuditContext Anonymous(HttpContext context, Guid? userId)
    {
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return new AuditContext(
            ActorType.Anonymous,
            ActorId: null,
            ActorName: "Anonymous",
            UserId: userId,
            IpAddress: context.Connection.RemoteIpAddress?.ToString(),
            UserAgent: userAgent.Length == 0 ? null : userAgent[..Math.Min(userAgent.Length, UserAgentLength)],
            TraceId: Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier);
    }

    private static async Task<AuditContext> ContextForAsync(
        HttpContext context, IMemberAccessProvider members, ITenantContext tenant, UserManager<User> users)
    {
        if (SupportAuthentication.Caller(context.User) is { } support)
        {
            return support.TenantId == tenant.TenantId
                ? PlatformAudit.Actor(Anonymous(context, userId: null), support.PlatformUserId, support.AdminName) with { SupportSessionId = support.SessionId }
                : Anonymous(context, userId: null);
        }

        Guid? userId = Guid.TryParse(users.GetUserId(context.User), out var id) ? id : null;
        var anonymous = Anonymous(context, userId);

        if (userId is null || tenant.TenantId is null || EndpointAccessMiddleware.IsOtherTenantsSession(context.User, tenant)
            || await members.GetAsync(context.RequestAborted) is not { } member)
        {
            return anonymous;
        }

        return anonymous with
        {
            ActorType = ActorType.StaffMember,
            ActorId = member.MembershipId,
            ActorName = member.DisplayName,
            DemoSessionId = Guid.TryParse(context.User.FindFirst(TenantClaimTypes.DemoSession)?.Value, out var demoSession) ? demoSession : null,
        };
    }
}

internal static class AuditContextApplicationBuilderExtensions
{
    public static IApplicationBuilder UseAuditContext(this IApplicationBuilder app) => app.UseMiddleware<AuditContextMiddleware>();
}
