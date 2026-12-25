using System.Security.Claims;
using Demo.Api.Errors;
using Demo.Api.Support;
using Demo.Data;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// What can't be undone needs a sign-in of the last 5 minutes; otherwise 403 <c>auth.step_up_required</c>, and the back
/// office asks the member to sign in again, which starts a new session. A demo persona has nothing to sign in with and
/// passes. So does a support session, whose admin gave a second factor to be allowed changes (D1.2i).
/// </summary>
internal static class RecentSignIn
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    /// <summary>Adds the check to an endpoint that already asks for a permission, which goes first.</summary>
    public static RouteHandlerBuilder RequireRecentSignIn(this RouteHandlerBuilder builder) => builder.AddEndpointFilter(async (context, next) =>
        await IsRecentAsync(context.HttpContext)
            ? await next(context)
            : ApiProblems.For(ErrorCatalogue.StepUpRequired, "Confirm it's you: sign in again to continue."));

    private static async Task<bool> IsRecentAsync(HttpContext context)
    {
        if (SupportAuthentication.IsSupport(context.User) || context.User.HasClaim(claim => claim.Type == TenantClaimTypes.DemoSession))
        {
            return true;
        }

        var since = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime - Window;
        return Guid.TryParse(context.User.FindFirstValue(TenantClaimTypes.SessionId), out var sessionId)
            && await context.RequestServices.GetRequiredService<DemoDbContext>().UserSessions
                .AnyAsync(session => session.Id == sessionId && session.CreatedAtUtc >= since, context.RequestAborted);
    }
}
