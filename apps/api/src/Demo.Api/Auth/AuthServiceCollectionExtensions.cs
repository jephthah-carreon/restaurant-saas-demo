using Demo.Data;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Auth;

internal static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// Registers Identity's account services and the tenant staff cookie: host-only, 12 h sliding, checked against its
    /// session row on each request and against the account's security stamp every 5 minutes.
    /// </summary>
    public static IServiceCollection AddTenantSignIn(this IServiceCollection services)
    {
        services.AddIdentityCore<User>()
            .AddSignInManager()
            .AddEntityFrameworkStores<DemoDbContext>()
            .AddClaimsPrincipalFactory<TenantUserClaimsFactory>();

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, options =>
            {
                options.Cookie.Name = "__Host-session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = SessionLifetimes.Idle;
                options.SlidingExpiration = true;
                options.EventsType = typeof(SessionCookieEvents);
            });
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<TimeProvider>((options, timeProvider) => options.TimeProvider = timeProvider);

        services.AddAuthorization();
        services.AddScoped<SessionStore>();
        services.AddScoped<SessionCookieEvents>();
        services.AddScoped<UnknownAccountPassword>();

        return services;
    }
}
