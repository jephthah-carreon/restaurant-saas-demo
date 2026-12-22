using System.Security.Claims;
using Demo.Data.Support;
using Demo.Platform.Tenancy;

namespace Demo.Api.Support;

/// <summary>The support session's own cookie on a tenant's host (D1.2k), apart from the tenant's staff sessions.</summary>
internal static class SupportAuthentication
{
    public const string Scheme = "Support";
    public const string CookieName = "__Host-support";

    private static readonly object _visitKey = new();

    /// <summary>Keeps the session the cookie check loaded, so the rest of the request reads it without asking again.</summary>
    public static void KeepVisit(HttpContext context, SupportVisit visit) => context.Items[_visitKey] = visit;

    /// <summary>The support session checked for this request; <see langword="null"/> outside a support session.</summary>
    public static SupportVisit? Visit(HttpContext context) => context.Items.TryGetValue(_visitKey, out var visit) ? visit as SupportVisit : null;

    public static bool IsSupport(ClaimsPrincipal user) => user.HasClaim(claim => claim.Type == TenantClaimTypes.SupportSession);

    /// <summary>The support session behind the request, or <see langword="null"/> when it isn't a support session.</summary>
    public static SupportCaller? Caller(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(TenantClaimTypes.SupportSession), out var sessionId)
        && Guid.TryParse(user.FindFirstValue(TenantClaimTypes.PlatformUser), out var platformUserId)
        && Guid.TryParse(user.FindFirstValue(TenantClaimTypes.TenantId), out var tenantId)
            ? new SupportCaller(sessionId, platformUserId, tenantId, user.FindFirstValue(ClaimTypes.Name) ?? "")
            : null;

    public static ClaimsPrincipal Principal(Guid sessionId, Guid platformUserId, Guid tenantId, string adminName) => new(new ClaimsIdentity(
        [
            new Claim(TenantClaimTypes.SupportSession, sessionId.ToString("D")),
            new Claim(TenantClaimTypes.PlatformUser, platformUserId.ToString("D")),
            new Claim(TenantClaimTypes.TenantId, tenantId.ToString("D")),
            new Claim(ClaimTypes.Name, adminName),
        ],
        Scheme));
}

/// <summary>Who is behind a support session's request.</summary>
internal sealed record SupportCaller(Guid SessionId, Guid PlatformUserId, Guid TenantId, string AdminName)
{
    /// <summary>How the back office and the tenant's records name them.</summary>
    public string DisplayName => $"Support: {AdminName} (platform staff)";
}

/// <summary>Endpoint metadata: a support session may call this endpoint, though it is for signed-in staff or changes something.</summary>
internal sealed class SupportSessionAllowed
{
    public static SupportSessionAllowed Instance { get; } = new();
}

internal static class SupportSessionAllowedExtensions
{
    /// <summary>Lets a support session call the endpoint: signed-in staff endpoints and changes refuse it otherwise.</summary>
    public static TBuilder AllowSupportSession<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(SupportSessionAllowed.Instance);
}
