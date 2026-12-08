using Microsoft.AspNetCore.Antiforgery;

namespace Demo.Api.Security;

/// <summary>
/// Cross-site request forgery defences (D5.7). Every tenant host is the same site, so SameSite=Lax doesn't stop a
/// write from a sibling subdomain: a write must come from the same origin and carry the antiforgery token.
/// </summary>
internal static class CsrfDefences
{
    public const string HeaderName = "X-XSRF-TOKEN";
    public const string TokenCookieName = "__Host-Antiforgery";

    /// <summary>The request token, readable by the browser app, which copies it into <see cref="HeaderName"/>.</summary>
    public const string ReadableCookieName = "__Host-XSRF-TOKEN";

    public const string OriginRefusedCode = "csrf.origin_refused";
    public const string TokenInvalidCode = "csrf.token_invalid";

    public static IServiceCollection AddCsrfDefences(this IServiceCollection services) =>
        services.AddAntiforgery(options =>
        {
            options.HeaderName = HeaderName;
            options.Cookie.Name = TokenCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });

    public static IApplicationBuilder UseCsrfDefences(this IApplicationBuilder app) =>
        app.UseMiddleware<CsrfDefencesMiddleware>();

    /// <summary>For endpoints called cross-site by design, such as signed webhooks; never for a browser app's writes.</summary>
    public static TBuilder DisableCsrfDefences<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new CsrfDefencesDisabled());

    /// <summary>Writes a request token for the current user into the readable cookie.</summary>
    public static void IssueToken(IAntiforgery antiforgery, HttpContext context)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        context.Response.Cookies.Append(ReadableCookieName, tokens.RequestToken!, ReadableCookie());
    }

    /// <summary>A request token belongs to one user, so the browser app fetches a new one after sign-in or sign-out.</summary>
    public static void ClearToken(HttpContext context) =>
        context.Response.Cookies.Delete(ReadableCookieName, ReadableCookie());

    private static CookieOptions ReadableCookie() => new()
    {
        HttpOnly = false,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };
}

internal sealed class CsrfDefencesDisabled;
