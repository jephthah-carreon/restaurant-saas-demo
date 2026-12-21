using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Api.Security;
using Demo.Data.Support;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Demo.Api.Support;

/// <summary>The tenant host's end of a support session's handoff (D1.2k): the admin app's one-time code for a support cookie.</summary>
internal static class SupportSignInEndpoints
{
    /// <summary>How long the support cookie outlives its session, so an ended session is refused rather than ignored.</summary>
    public static readonly TimeSpan CookieGrace = TimeSpan.FromMinutes(5);
    public static void Map(RouteGroupBuilder auth)
    {
        auth.MapPost("/support", SignInAsync)
            .WithRateLimit(RateLimits.SignIn)
            .AllowAnonymousAccess()
            .AllowSupportSession()
            .WithTags("Support")
            .WithSummary("Enter this restaurant's back office through a support session")
            .WithDescription("Exchanges the one-time code from the admin app's link for a support sign-in in this browser, until the "
                + "session ends. The code works once, within 60 seconds of the link, and only on its tenant's host.")
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SignInAsync(
        SupportSignInRequest request, SupportVisits visits, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.Code) || tenant.TenantId is not { } tenantId
            || await visits.ExchangeAsync(request.Code, cancellationToken) is not { } visit)
        {
            return ApiProblems.For(
                ErrorCatalogue.SupportHandoffInvalid, "This link has expired or was already used. Open the back office again from the admin app.");
        }

        await context.SignInAsync(
            SupportAuthentication.Scheme,
            SupportAuthentication.Principal(visit.Id, visit.PlatformUserId, tenantId, visit.AdminName),
            // Persistent, so the browser drops the cookie soon after the session's limit: an expired ticket is never checked,
            // and the cookie would otherwise keep choosing the support scheme over a staff session here. The grace keeps the
            // ticket valid a little longer, so a browser whose clock runs behind still has it checked, refused and deleted.
            new AuthenticationProperties
            {
                ExpiresUtc = new DateTimeOffset(visit.ExpiresAtUtc, TimeSpan.Zero) + CookieGrace,
                IsPersistent = true,
                AllowRefresh = false,
            });
        CsrfDefences.ClearToken(context);
        return TypedResults.NoContent();
    }
}

/// <summary>The code from the admin app's link.</summary>
public sealed record SupportSignInRequest
{
    /// <summary>The <c>code</c> from the link's fragment.</summary>
    public required string Code { get; init; }
}
