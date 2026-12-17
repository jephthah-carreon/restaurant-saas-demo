using System.Buffers;
using Demo.Platform.Tenancy;

namespace Demo.Api.PlatformTenants;

/// <summary>What a tenant's slug, currency and time zone may be.</summary>
internal static class TenantRules
{
    public const int SlugMinLength = 3;
    public const int SlugMaxLength = 63;
    public const int NameMaxLength = 200;

    /// <summary>
    /// Labels the platform uses itself or may use (D1.2e (3), D19.2 (4), D19.3 (1)); <c>demo-NN</c> is the visitor-tenant
    /// pool (D10.2 (6)).
    /// </summary>
    private static readonly HashSet<string> _reserved =
    [
        "admin", "api", "app", "assets", "billing", "blog", "cdn", "dashboard", "dev", "docs", "help", "localhost", "login",
        "mail", "manage", "media", "platform", "staging", "static", "status", "support", "test", "webhooks", "www",
    ];

    private static readonly SearchValues<char> _slugCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-");

    /// <summary>Why the slug can't be used; empty when it can.</summary>
    public static IReadOnlyList<string> SlugProblems(string slug)
    {
        if (slug.Length is < SlugMinLength or > SlugMaxLength)
        {
            return [$"Use {SlugMinLength} to {SlugMaxLength} characters."];
        }

        if (slug.AsSpan().ContainsAnyExcept(_slugCharacters))
        {
            return ["Use lower-case letters a–z, digits and hyphens only."];
        }

        if (slug.StartsWith('-') || slug.EndsWith('-'))
        {
            return ["Start and end with a letter or a digit."];
        }

        if (slug.StartsWith("xn--", StringComparison.Ordinal))
        {
            return ["This slug can't start with xn--."];
        }

        return _reserved.Contains(slug) || IsDemoPoolSlug(slug) ? ["This slug is reserved."] : [];
    }

    /// <summary>The currencies a market's prices can be in (D9.3): the AU market covers Australia and New Zealand.</summary>
    public static IReadOnlyList<string> CurrenciesFor(Market market) => market switch
    {
        Market.US => ["USD"],
        Market.AU => ["AUD", "NZD"],
        _ => throw new ArgumentOutOfRangeException(nameof(market), market, null),
    };

    /// <summary>Whether the id names an IANA time zone this server knows, such as <c>Australia/Sydney</c>.</summary>
    public static bool IsTimeZone(string id) =>
        id.Length is > 0 and <= 64
        && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
        && zone.HasIanaId;

    private static bool IsDemoPoolSlug(string slug) =>
        slug.Length == 7 && slug.StartsWith("demo-", StringComparison.Ordinal) && char.IsAsciiDigit(slug[5]) && char.IsAsciiDigit(slug[6]);
}
