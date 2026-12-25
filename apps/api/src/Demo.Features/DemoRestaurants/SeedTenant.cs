using Demo.Platform.Access;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;

namespace Demo.Features.DemoRestaurants;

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
    /// <summary>A fixed id, for a restaurant two databases must know by the same one; otherwise it gets a new id.</summary>
    public Guid? Id { get; init; }

    /// <summary>Roles of its own that it has besides those every tenant starts with.</summary>
    public IReadOnlyList<RoleDefinition> Roles { get; init; } = [];

    public string PersonaEmail(SeedPersona persona) => $"{persona.Key}@{Slug}.example.test";
}
