using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Demo.Api.Support;

internal static class SupportServiceCollectionExtensions
{
    public static IServiceCollection AddSupportAccess(this IServiceCollection services)
    {
        new AuthenticationBuilder(services).AddCookie(SupportAuthentication.Scheme, options =>
        {
            options.Cookie.Name = SupportAuthentication.CookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.Path = "/";
            options.SlidingExpiration = false;
            options.EventsType = typeof(SupportCookieEvents);
        });
        services.AddOptions<CookieAuthenticationOptions>(SupportAuthentication.Scheme)
            .Configure<TimeProvider>((options, timeProvider) => options.TimeProvider = timeProvider);
        services.AddScoped<SupportCookieEvents>();
        return services;
    }
}
