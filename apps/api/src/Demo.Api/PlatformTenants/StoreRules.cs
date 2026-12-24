namespace Demo.Api.PlatformTenants;

/// <summary>What a store's slug may be: the tenant slug rules, and no page of the tenant's own site, since a store is at /{slug}.</summary>
internal static class StoreRules
{
    private static readonly HashSet<string> _pages =
    [
        "accept-invite", "account", "cart", "checkout", "demo", "hubs", "menu", "orders", "reset-password", "sign-in",
        "table", "visit",
    ];

    /// <summary>Why the slug can't be used; empty when it can.</summary>
    public static IReadOnlyList<string> SlugProblems(string slug) =>
        _pages.Contains(slug) ? ["This slug is reserved."] : TenantRules.SlugProblems(slug);
}
