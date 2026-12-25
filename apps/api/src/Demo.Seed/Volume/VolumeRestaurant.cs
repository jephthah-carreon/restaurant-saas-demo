using Demo.Features.DemoRestaurants;
using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;

namespace Demo.Seed.Volume;

/// <summary>A store with what its orders need.</summary>
internal sealed record VolumeStore(Guid Id, string TimeZone, IReadOnlyList<SeedHours> Hours, IReadOnlyList<TaxComponent> Taxes);

/// <summary>An item with its price in minor units.</summary>
internal sealed record VolumeItem(Guid Id, string Name, long PriceMinor, TaxCategoryKind Tax);

/// <summary>The restaurant the orders are made for.</summary>
internal sealed record VolumeRestaurant(
    string Currency, bool PricesIncludeTax, Guid MenuId, PromoCode Promo, IReadOnlyList<VolumeStore> Stores, IReadOnlyList<VolumeItem> Items)
{
    private static readonly SeedPersona _analyst = new("analyst", "Amara Diallo", SeedRole.Custom(CustomRoleTemplates.Analyst));

    /// <summary>One of the demo's restaurants under a name of its own.</summary>
    public static SeedTenant SeedFor(VolumeOptions options)
    {
        var like = options.PricesIncludeTax ? DemoSeedData.Sunrise : DemoSeedData.HarborGrill;
        return like with { Id = BigDataBistro.TenantId, Slug = BigDataBistro.Slug, Name = BigDataBistro.Name, Personas = [_analyst], Roles = [CustomRoleTemplates.Analyst], HasUsOwnerTestAccount = false };
    }
}
