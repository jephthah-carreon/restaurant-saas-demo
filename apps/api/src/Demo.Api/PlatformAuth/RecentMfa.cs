using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Demo.Api.PlatformAuth;

/// <summary>
/// Risky platform actions need MFA in the last 5 minutes (D7.3 (3)); otherwise 403 <c>auth.step_up_required</c>, and the
/// admin app asks for a code and calls <c>POST /api/platform/auth/step-up</c>.
/// </summary>
internal static class RecentMfa
{
    public const string Policy = "PlatformRecentMfa";

    public static IServiceCollection AddRecentMfaPolicy(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(PlatformAuthentication.Scheme)
            .RequireAuthenticatedUser()
            .AddRequirements(new RecentMfaRequirement()));
        services.AddSingleton<IAuthorizationHandler, RecentMfaHandler>();
        return services;
    }

    /// <summary>Adds the step-up check to an endpoint that already lets platform staff in.</summary>
    public static TBuilder RequireRecentMfa<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(Policy).WithMetadata(Problem(StatusCodes.Status403Forbidden));

    internal static ProducesResponseTypeMetadata Problem(int status) =>
        new(status, typeof(ProblemDetails), ["application/problem+json"]);

    private sealed class RecentMfaRequirement : IRefusalRequirement
    {
        public ErrorDefinition Error => ErrorCatalogue.StepUpRequired;

        public string Detail => "Confirm it's you: enter a code from your authenticator app to continue.";
    }

    private sealed class RecentMfaHandler(TimeProvider timeProvider) : AuthorizationHandler<RecentMfaRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, RecentMfaRequirement requirement)
        {
            if (PlatformSession.IsDemo(context.User)
                || (PlatformSession.MfaAt(context.User) is { } mfaAt && timeProvider.GetUtcNow() - mfaAt <= PlatformAuthentication.StepUpWindow))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }
}

internal static class PlatformAccess
{
    /// <summary>Lets in platform staff with a full session (signed in with MFA) on the admin host.</summary>
    public static TBuilder RequirePlatformStaff<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireSignedIn(PlatformAuthentication.StaffPolicy)
            .WithMetadata(RecentMfa.Problem(StatusCodes.Status401Unauthorized), RecentMfa.Problem(StatusCodes.Status403Forbidden));
}
