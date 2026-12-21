using Demo.Api.Auth;
using Demo.Api.Configuration;
using Demo.Api.Support;
using Demo.Data.Identity;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.PlatformAuth;

internal static class PlatformSignInServiceCollectionExtensions
{
    /// <summary>
    /// Registers Identity for platform staff and their two cookies, both host-only on the admin host: the session (30 min
    /// sliding, 8 h absolute, stamp checked every 5 minutes) and the 5-minute wait for the second factor. Lockout and
    /// password rules are the tenant accounts' (one <see cref="IdentityOptions"/>). Platform passkeys belong to
    /// <c>admin.&lt;domain&gt;</c> (D7.3 (4)).
    /// </summary>
    public static IServiceCollection AddPlatformSignIn(this IServiceCollection services)
    {
        services.AddIdentityCore<PlatformUser>()
            .AddSignInManager<PlatformSignInManager>()
            .AddUserStore<PlatformUserStore>()
            .AddClaimsPrincipalFactory<PlatformClaimsFactory>();

        // A request is authenticated with the session of its host's kind: platform staff on the admin host, tenant staff
        // elsewhere, or a support session on a tenant's host when its cookie is there. Antiforgery tokens and
        // authorization policies without a scheme then see the same user.
        services.AddAuthentication(options => options.DefaultScheme = PlatformAuthentication.HostSessionScheme)
            .AddPolicyScheme(PlatformAuthentication.HostSessionScheme, displayName: null, options =>
                options.ForwardDefaultSelector = context => IsAdminHost(context)
                    ? PlatformAuthentication.Scheme
                    : context.Request.Cookies.ContainsKey(SupportAuthentication.CookieName)
                        ? SupportAuthentication.Scheme
                        : IdentityConstants.ApplicationScheme)
            .AddCookie(PlatformAuthentication.Scheme, options =>
            {
                options.Cookie.Name = PlatformAuthentication.SessionCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = PlatformAuthentication.Idle;
                options.SlidingExpiration = true;
                options.EventsType = typeof(PlatformCookieEvents);
            })
            .AddCookie(PlatformAuthentication.SecondFactorScheme, options =>
            {
                options.Cookie.Name = PlatformAuthentication.SecondFactorCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = PlatformAuthentication.SecondFactor;
                options.SlidingExpiration = false;
            });
        foreach (var scheme in (string[])[PlatformAuthentication.Scheme, PlatformAuthentication.SecondFactorScheme])
        {
            services.AddOptions<CookieAuthenticationOptions>(scheme)
                .Configure<TimeProvider>((options, timeProvider) => options.TimeProvider = timeProvider);
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(PlatformAuthentication.StaffPolicy, policy => policy
                .AddAuthenticationSchemes(PlatformAuthentication.Scheme)
                .RequireAuthenticatedUser()
                .RequireMfaSetupDone(
                    PlatformClaimTypes.MfaSetup,
                    "Platform staff must use MFA. Set up an authenticator app to continue."))
            .AddPolicy(PlatformAuthentication.SetupAllowedPolicy, policy => policy
                .AddAuthenticationSchemes(PlatformAuthentication.Scheme)
                .RequireAuthenticatedUser());

        services.AddScoped<IPasskeyHandler<PlatformUser>>(provider => new PasskeyHandler<PlatformUser>(
            provider.GetRequiredService<UserManager<PlatformUser>>(),
            Options.Create(new IdentityPasskeyOptions
            {
                ServerDomain = $"{RequestHost.PlatformLabel}.{provider.GetRequiredService<IOptions<AppOptions>>().Value.BaseDomain}",
            })));

        services.AddScoped<PlatformCookieEvents>();
        services.AddScoped<PlatformMfa>();
        services.AddScoped<PlatformAudit>();
        services.AddScoped<PlatformUsers.TenantLoginScopes>();
        return services;
    }

    public static bool IsAdminHost(HttpContext context) => RequestHost.Classify(
            new HostString(context.Request.Headers.Host.ToString()).Host,
            context.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value.BaseDomain)
        .Kind == HostKind.Platform;
}
