using Demo.Api.Configuration;
using Demo.Data;
using Demo.Data.Identity;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Demo.Api.Auth;

internal static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// Registers Identity's account services and the tenant staff cookie: host-only, 12 h sliding, checked against its
    /// session row on each request and against the account's security stamp every 5 minutes. Five failed attempts lock
    /// an account for 15 minutes (D7.3 (5)); a correct password for an account with MFA waits 5 minutes for the second
    /// factor in its own cookie.
    /// </summary>
    public static IServiceCollection AddTenantSignIn(this IServiceCollection services)
    {
        services.AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                // The user name is the email, which invites already check; Identity's default character list would
                // refuse valid addresses such as o'brien@example.com at accept time.
                options.User.AllowedUserNameCharacters = string.Empty;
            })
            .AddSignInManager()
            .AddEntityFrameworkStores<DemoDbContext>()
            .AddUserStore<DemoUserStore>()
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
            })
            .AddCookie(IdentityConstants.TwoFactorUserIdScheme, options =>
            {
                options.Cookie.Name = "__Host-two-factor";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.ExpireTimeSpan = SessionLifetimes.SecondFactor;
                options.SlidingExpiration = false;
            });
        foreach (var scheme in (string[])[IdentityConstants.ApplicationScheme, IdentityConstants.TwoFactorUserIdScheme])
        {
            services.AddOptions<CookieAuthenticationOptions>(scheme)
                .Configure<TimeProvider>((options, timeProvider) => options.TimeProvider = timeProvider);
        }

        // One passkey works on every tenant host: its relying party is the bare domain, not the host (D7.3 (4)).
        services.AddOptions<IdentityPasskeyOptions>()
            .Configure<IOptions<AppOptions>>((options, app) => options.ServerDomain = app.Value.BaseDomain);

        services.AddMfaSetupPolicy();
        services.AddScoped<SessionStore>();
        services.AddScoped<PasswordResets>();
        services.AddScoped<SessionCookieEvents>();
        services.AddScoped<UnknownAccountPassword>();
        services.AddScoped(typeof(AuthenticatorCodes<>));
        services.AddScoped<FailedAttempts>();
        services.AddSingleton<UsedPasskeyChallenges>();
        services.AddSingleton<SignInAttemptLock>();
        services.AddScoped<MfaAccount>();
        services.AddScoped<InviteWriter>();

        return services;
    }
}
