using Demo.Platform.Access;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;

namespace Demo.Seed;

/// <summary>A seeded store with its weekly hours and the taxes of the place it is in.</summary>
public sealed record SeedStore(string Slug, string Name, string TimeZone, IReadOnlyList<SeedHours> Hours, TaxPreset Taxes, string? TaxId = null);

/// <summary>Opening hours that several days share.</summary>
public sealed record SeedHours(TimeOnly OpensAt, TimeOnly ClosesAt, params DayOfWeek[] Days);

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

/// <summary>A promo code for the checkout: a percent off, or an amount off orders that come to a minimum.</summary>
public sealed record SeedPromoCode(string Code, int? Percent = null, long? AmountMinor = null, long? MinimumMinor = null);

/// <summary>A seeded tenant with its stores, personas, menu, promo code and whether the US Owner test account is one of its members.</summary>
public sealed record SeedTenant(
    string Slug,
    string Name,
    Market Market,
    string Currency,
    IReadOnlyList<SeedStore> Stores,
    IReadOnlyList<SeedPersona> Personas,
    SeedMenu Menu,
    SeedPromoCode PromoCode,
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

    /// <summary>All zeros, so it can't be a real business's number.</summary>
    private const string SydneyAbn = "00 000 000 000";

    public const int TablesPerStore = 4;

    // Late on Friday and Saturday, past midnight.
    private static readonly SeedHours[] _grillHours =
    [
        new(new(11, 0), new(22, 0), DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday),
        new(new(11, 0), new(1, 0), DayOfWeek.Friday, DayOfWeek.Saturday),
        new(new(10, 0), new(21, 0), DayOfWeek.Sunday),
    ];

    // Lunch and dinner, closed on Monday.
    private static readonly SeedHours[] _noodleBarHours =
    [
        new(new(11, 30), new(14, 30), DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday),
        new(new(17, 0), new(22, 0), DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday),
        new(new(11, 30), new(22, 0), DayOfWeek.Saturday, DayOfWeek.Sunday),
    ];

    public static SeedTenant HarborGrill { get; } = new(
        "harbor-grill",
        "Harbor Grill",
        Market.US,
        "USD",
        [
            new("chicago", "Harbor Grill Chicago", "America/Chicago", _grillHours, TaxPresets.Chicago),
            new("austin", "Harbor Grill Austin", "America/Chicago", _grillHours, TaxPresets.Austin),
        ],
        [
            new("owner", "Mia Chen", SeedRole.System(SystemRoles.Owner)),
            new("manager", "Diego Ramirez", SeedRole.System(SystemRoles.Manager), StoreSlug: "chicago"),
            new("reports", "Priya Patel", SeedRole.System(SystemRoles.Reports)),
            new("auditor", "Sam Okafor", SeedRole.Custom(CustomRoleTemplates.Auditor)),
        ],
        DemoMenus.HarborGrill,
        new("WELCOME10", Percent: 10),
        HasUsOwnerTestAccount: true);

    public static SeedTenant Sunrise { get; } = new(
        "sunrise",
        "Sunrise Noodle Bar",
        Market.AU,
        "AUD",
        [new("sydney", "Sunrise Noodle Bar Sydney", "Australia/Sydney", _noodleBarHours, TaxPresets.Sydney, SydneyAbn)],
        [new("owner", "Olivia Nguyen", SeedRole.System(SystemRoles.Owner))],
        DemoMenus.Sunrise,
        new("NOODLES5", AmountMinor: 500, MinimumMinor: 3000));

    public static IReadOnlyList<SeedTenant> Tenants { get; } = [HarborGrill, Sunrise];
}
