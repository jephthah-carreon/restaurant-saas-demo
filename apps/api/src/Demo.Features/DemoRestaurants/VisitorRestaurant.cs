using Demo.Platform.Access;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;

namespace Demo.Features.DemoRestaurants;

/// <summary>What a visitor's own restaurant starts with (D1.2m): one store that is open day and night, so it takes orders whenever it is made.</summary>
public static class VisitorRestaurant
{
    /// <summary>The key of its one persona, added last: a restaurant without it isn't set up yet.</summary>
    public const string OwnerKey = "owner";

    // The same opening and closing time is 24 hours.
    private static readonly SeedHours[] _always = [new(new(0, 0), new(0, 0), Enum.GetValues<DayOfWeek>())];

    private static readonly SeedPersona[] _owner = [new(OwnerKey, "Demo owner", SeedRole.System(SystemRoles.Owner))];

    public static SeedTenant For(string slug, string name, Market market) => market == Market.AU
        ? new(slug, name, market, "AUD", [new("main", name, "Australia/Sydney", _always, TaxPresets.Sydney, "00 000 000 000")], _owner, DemoMenus.Sunrise, new("WELCOME10", Percent: 10))
        : new(slug, name, market, "USD", [new("main", name, "America/Chicago", _always, TaxPresets.Chicago)], _owner, DemoMenus.HarborGrill, new("WELCOME10", Percent: 10));
}
