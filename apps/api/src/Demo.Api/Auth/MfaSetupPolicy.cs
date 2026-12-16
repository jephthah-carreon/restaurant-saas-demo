using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Demo.Api.Auth;

/// <summary>
/// A session signed in to a restaurant that requires MFA, by an account without any, carries the
/// <see cref="TenantClaimTypes.MfaSetup"/> claim. The default policy refuses it with 403 <c>auth.mfa_setup_required</c>;
/// only endpoints under <see cref="SetupAllowed"/> ("Your MFA") let it through.
/// </summary>
internal static class MfaSetupPolicy
{
    public const string SetupAllowed = "MfaSetupAllowed";
    public const string RequiredValue = "required";
    public const string SetupRequiredCode = "auth.mfa_setup_required";

    public static IServiceCollection AddMfaSetupPolicy(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new SetupDoneRequirement())
                .Build())
            .AddPolicy(SetupAllowed, policy => policy.RequireAuthenticatedUser());
        services.AddSingleton<IAuthorizationHandler, SetupDoneHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, SetupRequiredResultHandler>();
        return services;
    }

    private sealed class SetupDoneRequirement : IAuthorizationRequirement;

    private sealed class SetupDoneHandler : AuthorizationHandler<SetupDoneRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SetupDoneRequirement requirement)
        {
            if (!context.User.HasClaim(TenantClaimTypes.MfaSetup, RequiredValue))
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
                && authorizeResult.AuthorizationFailure?.FailedRequirements.OfType<SetupDoneRequirement>().Any() == true)
            {
                return TypedResults.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: "Set up MFA first",
                        detail: "This restaurant requires MFA for all staff. Set up an authenticator app or a passkey to continue.",
                        extensions: new Dictionary<string, object?> { ["code"] = SetupRequiredCode })
                    .ExecuteAsync(context);
            }

            return _default.HandleAsync(next, context, policy, authorizeResult);
        }
    }
}
