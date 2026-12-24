using Demo.Features.DemoRestaurants;
using Demo.Platform.Access;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;

namespace Demo.Seed;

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
