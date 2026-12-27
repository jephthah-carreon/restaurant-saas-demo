using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Menus;

/// <summary>The menu rows every tenant starts with.</summary>
public static class TenantMenus
{
    private static readonly (TaxCategoryKind Kind, string Name)[] _taxCategories =
    [
        (TaxCategoryKind.PreparedFood, "Prepared food"),
        (TaxCategoryKind.SoftDrink, "Canned and bottled soft drinks"),
        (TaxCategoryKind.NonTaxable, "Not taxed"),
    ];

    /// <summary>The lock that changes to a tenant's menu, to its stores' taxes and delivery fees, and to the currency they are in, take in turn.</summary>
    public static string LockName(Guid tenantId) => $"menu:{tenantId:N}";

    /// <summary>Adds the scope tenant's main menu and the tax categories it lacks.</summary>
    public static async Task ProvisionMenuAsync(this DemoDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Menus.AnyAsync(cancellationToken))
        {
            db.Menus.Add(new Menu { Name = Menu.MainName });
        }

        var existing = await db.TaxCategories.Select(category => category.Kind).ToListAsync(cancellationToken);
        db.TaxCategories.AddRange(_taxCategories
            .Where(category => !existing.Contains(category.Kind))
            .Select(category => new TaxCategory { Kind = category.Kind, Name = category.Name }));
        await db.SaveChangesAsync(cancellationToken);
    }
}
