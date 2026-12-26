using System.Security.Cryptography;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.PlatformAuth;
using Demo.Api.RateLimiting;
using Demo.Api.Security;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.DemoSignIn;

/// <summary>
/// Demo sign-in (D7.2): a tenant host's shared persona accounts by fixed key, and a temporary staff identity per visitor
/// on the admin host (D1.2m). Answers 404 unless <see cref="DemoOptions.Enabled"/>.
/// </summary>
internal static class DemoSignInEndpoints
{
    /// <summary>The keys a persona can have; any other key is 404 without a lookup.</summary>
    public static readonly IReadOnlySet<string> PersonaKeys = new HashSet<string>(["owner", "manager", "reports", "auditor", "analyst"], StringComparer.Ordinal);

    public static void MapTenant(RouteGroupBuilder auth)
    {
        auth.MapPost("/demo/{persona}", SignInAsPersonaAsync)
            .WithRateLimit(RateLimits.DemoSignIn)
            .AllowAnonymousAccess()
            .AddEndpointFilter(OnlyWhenEnabled)
            .WithTags("Demo")
            .WithSummary("Sign in as one of this restaurant's demo personas")
            .WithDescription("persona is a fixed key: owner, manager, reports, auditor or analyst. Signs in this tenant's shared demo account "
                + "with that key for 2 hours, without a password or MFA; a new session each time. 404 for any other key, a key "
                + "this tenant has no persona for, or when demo sign-in is off.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    public static void MapPlatform(RouteGroupBuilder platform)
    {
        platform.MapPost("/auth/demo", SignInAsDemoAdminAsync)
            .WithRateLimit(RateLimits.DemoAdmin)
            .AllowAnonymousAccess()
            .AddEndpointFilter(OnlyWhenEnabled)
            .WithTags("Demo")
            .WithSummary("Sign in as a temporary demo platform admin")
            .WithDescription("Makes a new staff identity for this visitor (\"Demo admin #1234\"), deleted after 24 hours, and signs "
                + "it in for 2 hours with MFA and step-up counted as done. 404 when demo sign-in is off.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    internal static async ValueTask<object?> OnlyWhenEnabled(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.RequestServices.GetRequiredService<IOptionsSnapshot<DemoOptions>>().Value.Enabled
            ? await next(context)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<SignInResponse>, NotFound>> SignInAsPersonaAsync(
        string persona,
        SignInManager<User> signIn,
        SessionStore sessions,
        ITenantContext tenant,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!PersonaKeys.Contains(persona)
            || await sessions.FindDemoPersonaAsync(persona, cancellationToken) is not { } member
            || await signIn.UserManager.FindByIdAsync(member.UserId.ToString()) is not { } user)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(await AuthEndpoints.StartSessionAsync(
            signIn, sessions, user, member.MembershipId, tenant, context, cancellationToken, demo: true));
    }

    private static async Task<Ok<PlatformSignInResponse>> SignInAsDemoAdminAsync(
        UserManager<PlatformUser> users, PlatformMfa mfa, DemoStaffCleanup cleanup, HttpContext context,
        CancellationToken cancellationToken)
    {
        await cleanup.DeleteExpiredAsync(cancellationToken);

        var email = $"demo-{Guid.NewGuid():N}@demo.example.test";
        var admin = new PlatformUser
        {
            UserName = email,
            Email = email,
            DisplayName = $"Demo admin #{RandomNumberGenerator.GetInt32(1000, 10000)}",
            IsDemo = true,
        };
        var created = await users.CreateAsync(admin);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException($"Couldn't make a demo admin: {string.Join(" ", created.Errors.Select(error => error.Description))}");
        }

        await context.SignOutAsync(PlatformAuthentication.SecondFactorScheme);
        await mfa.StartDemoSessionAsync(admin, cancellationToken);
        CsrfDefences.ClearToken(context);
        return TypedResults.Ok(new PlatformSignInResponse(MfaSetupRequired: false));
    }
}
