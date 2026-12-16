using Demo.Platform.Access;
using Demo.Platform.Tenancy;

namespace Demo.Seed;

/// <summary>A seeded store.</summary>
public sealed record SeedStore(string Slug, string Name, string TimeZone);

/// <summary>A shared demo account in one tenant: signed in through the demo handoff only, never with a password (D7.2 (1)).</summary>
/// <param name="Key">The persona's fixed key in its tenant, such as <c>owner</c>.</param>
/// <param name="DisplayName">The name the persona has as a member of the tenant.</param>
/// <param name="RoleName">The tenant role it holds, by name.</param>
public sealed record SeedPersona(string Key, string DisplayName, string RoleName);

/// <summary>A seeded tenant with its stores and personas.</summary>
public sealed record SeedTenant(string Slug, string Name, Market Market, string Currency, IReadOnlyList<SeedStore> Stores, IReadOnlyList<SeedPersona> Personas)
{
    public string PersonaEmail(SeedPersona persona) => $"{persona.Key}@{Slug}.example.test";
}

/// <summary>
/// The demo's own tenants (D1.7a), personas (D2.1) and test accounts (D7.2 (5)). Names are placeholders (D1.7b). Slugs
/// stay clear of the smoke tenants <c>smoke-a</c> and <c>smoke-b</c>.
/// </summary>
public static class DemoSeedData
{
    public const string UsOwnerEmail = "us-owner@harbor-grill.example.test";
    public const string UsOwnerName = "Jordan Lee";
    public const string PlatformAdminEmail = "admin@platform.example.test";
    public const string PlatformAdminName = "Platform admin";

    public static SeedTenant HarborGrill { get; } = new(
        "harbor-grill",
        "Harbor Grill",
        Market.US,
        "USD",
        [new("chicago", "Harbor Grill Chicago", "America/Chicago"), new("austin", "Harbor Grill Austin", "America/Chicago")],
        [
            new("owner", "Mia Chen", SystemRoles.Owner.Name),
            new("manager", "Diego Ramirez", SystemRoles.Manager.Name),
            new("reports", "Priya Patel", SystemRoles.Reports.Name),
            new("auditor", "Sam Okafor", CustomRoleTemplates.Auditor.Name),
        ]);

    public static SeedTenant Sunrise { get; } = new(
        "sunrise",
        "Sunrise Noodle Bar",
        Market.AU,
        "AUD",
        [new("sydney", "Sunrise Noodle Bar Sydney", "Australia/Sydney")],
        [new("owner", "Olivia Nguyen", SystemRoles.Owner.Name)]);

    public static IReadOnlyList<SeedTenant> Tenants { get; } = [HarborGrill, Sunrise];
}
