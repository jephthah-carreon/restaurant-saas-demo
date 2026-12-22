using Demo.Platform.Access;
using Demo.Platform.Tenancy;

namespace Demo.Seed;

/// <summary>A seeded store.</summary>
public sealed record SeedStore(string Slug, string Name, string TimeZone);

/// <summary>A tenant role a seeded member holds: a system role by its key, or the tenant's own role by name.</summary>
public sealed record SeedRole(string? SystemKey, string Name)
{
    public static SeedRole System(RoleDefinition role) => new(role.Key, role.Name);

    public static SeedRole Custom(RoleDefinition template) => new(null, template.Name);
}

/// <summary>A shared demo account in one tenant: signed in through the demo handoff only, never with a password (D7.2 (1)).</summary>
/// <param name="Key">The persona's fixed key in its tenant, such as <c>owner</c>.</param>
/// <param name="DisplayName">The name the persona has as a member of the tenant.</param>
/// <param name="Role">The tenant role it holds.</param>
/// <param name="StoreSlug">The one store it works in; <see langword="null"/> for every store.</param>
public sealed record SeedPersona(string Key, string DisplayName, SeedRole Role, string? StoreSlug = null);

/// <summary>A seeded tenant with its stores, personas, menu and whether the US Owner test account is one of its members.</summary>
public sealed record SeedTenant(
    string Slug,
    string Name,
    Market Market,
    string Currency,
    IReadOnlyList<SeedStore> Stores,
    IReadOnlyList<SeedPersona> Personas,
    SeedMenu Menu,
    bool HasUsOwnerTestAccount = false)
{
    public string PersonaEmail(SeedPersona persona) => $"{persona.Key}@{Slug}.example.test";
}

/// <summary>
/// The demo's own tenants (D1.7a), personas (D2.1) and test accounts (D7.2 (5)). Names are placeholders (D1.7b). Slugs
/// stay clear of the smoke tenants <c>smoke-a</c> and <c>smoke-b</c>, and test accounts use their own mail domain so a
/// persona key can never name one.
/// </summary>
public static class DemoSeedData
{
    public const string UsOwnerEmail = "us-owner@test-accounts.example.test";
    public const string UsOwnerName = "Jordan Lee";
    public const string PlatformAdminEmail = "admin@test-accounts.example.test";
    public const string PlatformAdminName = "Platform admin";

    public static SeedTenant HarborGrill { get; } = new(
        "harbor-grill",
        "Harbor Grill",
        Market.US,
        "USD",
        [new("chicago", "Harbor Grill Chicago", "America/Chicago"), new("austin", "Harbor Grill Austin", "America/Chicago")],
        [
            new("owner", "Mia Chen", SeedRole.System(SystemRoles.Owner)),
            new("manager", "Diego Ramirez", SeedRole.System(SystemRoles.Manager), StoreSlug: "chicago"),
            new("reports", "Priya Patel", SeedRole.System(SystemRoles.Reports)),
            new("auditor", "Sam Okafor", SeedRole.Custom(CustomRoleTemplates.Auditor)),
        ],
        DemoMenus.HarborGrill,
        HasUsOwnerTestAccount: true);

    public static SeedTenant Sunrise { get; } = new(
        "sunrise",
        "Sunrise Noodle Bar",
        Market.AU,
        "AUD",
        [new("sydney", "Sunrise Noodle Bar Sydney", "Australia/Sydney")],
        [new("owner", "Olivia Nguyen", SeedRole.System(SystemRoles.Owner))],
        DemoMenus.Sunrise);

    public static IReadOnlyList<SeedTenant> Tenants { get; } = [HarborGrill, Sunrise];
}
