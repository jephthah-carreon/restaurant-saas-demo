using Demo.Api.Errors;
using Demo.Api.PlatformAuth;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Demo.Api.Auth;

/// <summary>
/// A session signed in to a restaurant that requires MFA, by an account without any, carries the
/// <see cref="TenantClaimTypes.MfaSetup"/> claim. The default policy refuses it with 403 <c>auth.mfa_setup_required</c>;
/// only endpoints under <see cref="SetupAllowed"/> ("Your MFA") let it through. It refuses a platform session that
/// still has to set MFA up as well, so a platform endpoint that names no platform policy can't skip platform MFA.
/// </summary>
internal static class MfaSetupPolicy
{
    public const string SetupAllowed = "MfaSetupAllowed";
    public const string RequiredValue = "required";

    public static IServiceCollection AddMfaSetupPolicy(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(_tenantSetupDone, _platformSetupDone)
                .Build())
            .AddPolicy(SetupAllowed, policy => policy.RequireAuthenticatedUser());
        services.AddSingleton<IAuthorizationHandler, SetupDoneHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, SetupRequiredResultHandler>();
        return services;
    }

    private static readonly SetupDoneRequirement _tenantSetupDone = new(
        TenantClaimTypes.MfaSetup,
        "This restaurant requires MFA for all staff. Set up an authenticator app or a passkey to continue.");

    private static readonly SetupDoneRequirement _platformSetupDone = new(
        PlatformClaimTypes.MfaSetup,
        "Platform staff must use MFA. Set up an authenticator app to continue.");

    /// <summary>
    /// Refuses a session whose principal carries <paramref name="claimType"/> with 403 <c>auth.mfa_setup_required</c> and
    /// <paramref name="detail"/>.
    /// </summary>
    public static AuthorizationPolicyBuilder RequireMfaSetupDone(this AuthorizationPolicyBuilder policy, string claimType, string detail) =>
        policy.AddRequirements(new SetupDoneRequirement(claimType, detail));

    private sealed record SetupDoneRequirement(string ClaimType, string Detail) : IRefusalRequirement
    {
        public ErrorDefinition Error => ErrorCatalogue.MfaSetupRequired;
    }

    private sealed class SetupDoneHandler : AuthorizationHandler<SetupDoneRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SetupDoneRequirement requirement)
        {
            if (!context.User.HasClaim(requirement.ClaimType, RequiredValue))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class SetupRequiredResultHandler : IAuthorizationMiddlewareResultHandler
    {
        private readonly AuthorizationMiddlewareResultHandler _default = new();

        public Task HandleAsync(
            RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
        {
            if (authorizeResult.Forbidden
                && authorizeResult.AuthorizationFailure?.FailedRequirements.OfType<IRefusalRequirement>().FirstOrDefault() is { } refusal)
            {
                return ApiProblems.For(refusal.Error, refusal.Detail).ExecuteAsync(context);
            }

            return _default.HandleAsync(next, context, policy, authorizeResult);
        }
    }
}

/// <summary>An authorization requirement whose failure is answered with its own error code instead of a bare 403.</summary>
internal interface IRefusalRequirement : IAuthorizationRequirement
{
    ErrorDefinition Error { get; }

    string Detail { get; }
}
