using Demo.Data;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>The demo restaurants' menus (D9.3, D10.5).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MenuSeedTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        await SeedRows.SeedAsync(sql);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("harbor-grill")]
    [InlineData("sunrise")]
    public async Task Every_seeded_item_is_in_a_category_and_every_category_has_items(string slug)
    {
        await InTenantAsync(slug, async db =>
        {
            (await db.MenuItems.CountAsync(Ct)).ShouldBeGreaterThanOrEqualTo(10);
            (await db.MenuItems.Where(item => !db.CategoryItems.Any(link => link.MenuItemId == item.Id)).Select(item => item.Name).ToListAsync(Ct)).ShouldBeEmpty();
            (await db.Categories.Where(category => !db.CategoryItems.Any(link => link.CategoryId == category.Id)).Select(category => category.Name).ToListAsync(Ct)).ShouldBeEmpty();
            (await db.MenuItems.Select(item => item.PresetImageKey).ToListAsync(Ct)).ShouldAllBe(key => key != null && PresetImages.Has(key));
            (await db.ModifierGroups.Where(group => group.MinSelections > db.ModifierOptions.Count(option => option.ModifierGroupId == group.Id)).AnyAsync(Ct)).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Harbor_Grill_sells_one_canned_soft_drink_reuses_a_group_and_lists_a_dish_twice()
    {
        await InTenantAsync("harbor-grill", async db =>
        {
            var softDrinks = db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.SoftDrink).Select(category => category.Id);
            (await db.MenuItems.Where(item => softDrinks.Contains(item.TaxCategoryId)).Select(item => item.Name).ToListAsync(Ct)).ShouldBe(["Canned cola"]);
            (await db.MenuItemModifierGroups.GroupBy(link => link.ModifierGroupId).AnyAsync(links => links.Count() > 1, Ct)).ShouldBeTrue();
            (await db.CategoryItems.GroupBy(link => link.MenuItemId).AnyAsync(links => links.Count() > 1, Ct)).ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData("harbor-grill", "Harbor burger meal", "Harbor burger", "Canned cola")]
    [InlineData("sunrise", "Ramen set", "Tonkotsu ramen", "Canned lemonade")]
    public async Task Each_restaurant_has_a_combo_that_costs_less_than_its_parts(string slug, string name, string main, string drink)
    {
        await InTenantAsync(slug, async db =>
        {
            var combo = await db.MenuItems.SingleAsync(item => item.Kind == MenuItemKind.Combo, Ct);
            combo.Name.ShouldBe(name);
            var groups = await db.MenuItemModifierGroups.Where(link => link.MenuItemId == combo.Id).OrderBy(link => link.SortOrder).Select(link => link.ModifierGroupId).ToListAsync(Ct);
            var options = await db.ModifierOptions.Where(option => groups.Contains(option.ModifierGroupId)).ToListAsync(Ct);
            var items = await db.MenuItems.ToDictionaryAsync(item => item.Id, Ct);
            options.ShouldAllBe(option => option.LinkedMenuItemId != null && items[option.LinkedMenuItemId.Value].Kind == MenuItemKind.Standard);
            var chosen = groups.SelectMany(group => options.Where(option => option.ModifierGroupId == group && option.IsDefault)).Select(option => items[option.LinkedMenuItemId!.Value]).ToList();
            chosen.ShouldContain(item => item.Name == main);
            chosen.ShouldContain(item => item.Name == drink);
            var dearest = groups.Max(group => options.Where(option => option.ModifierGroupId == group).Max(option => option.PriceDelta));
            dearest.ShouldBeGreaterThan(0);
            var dishes = groups.ConvertAll(group => options.Where(option => option.ModifierGroupId == group).Select(option => items[option.LinkedMenuItemId!.Value].BasePrice - option.PriceDelta).ToList());
            combo.BasePrice.ShouldBeLessThan(dishes.Sum(prices => prices.Min()), "whichever dishes are chosen");
            var mains = options.Where(option => option.ModifierGroupId == groups[0]).Select(option => option.LinkedMenuItemId!.Value);
            items.Values.Where(item => item.MealUpgradeComboId == combo.Id).Select(item => item.Id).ShouldBe(mains, ignoreOrder: true);
        });
    }

    [Fact]
    public async Task A_restaurant_made_before_combos_gets_one_from_the_dishes_it_still_has()
    {
        await RemoveCombosAsync();
        await InTenantAsync("harbor-grill", async db =>
        {
            (await db.MenuItems.SingleAsync(item => item.Name == "Harbor burger", Ct)).Name = "Our burger";
            (await db.MenuItems.SingleAsync(item => item.Name == "Canned cola", Ct)).ArchivedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(Ct);
        });

        await SeedRows.SeedAsync(sql);
        await SeedRows.SeedAsync(sql);

        await InTenantAsync("harbor-grill", async db =>
        {
            var combo = await db.MenuItems.SingleAsync(item => item.Kind == MenuItemKind.Combo, Ct);
            var options = await db.ModifierOptions.Where(option => option.LinkedMenuItemId != null).Select(option => new { option.Name, option.IsDefault }).ToListAsync(Ct);
            options.Select(option => option.Name).ShouldBe(["Smokehouse burger", "Garden burger", "Fountain soda", "Iced tea"], ignoreOrder: true);
            options.Where(option => option.IsDefault).Select(option => option.Name).ShouldBe(["Smokehouse burger", "Fountain soda"], ignoreOrder: true);
            var category = await db.CategoryItems.Where(link => link.MenuItemId == combo.Id).Select(link => link.CategoryId).SingleAsync(Ct);
            (await db.Categories.OrderBy(row => row.SortOrder).LastAsync(Ct)).Id.ShouldBe(category, "the categories a visitor arranged stay where they are");
        });
    }

    [Fact]
    public async Task No_combo_is_added_without_dishes_for_it_or_after_it_was_archived()
    {
        await RemoveCombosAsync();
        await InTenantAsync("harbor-grill", async db =>
        {
            (await db.MenuItems.Where(item => item.Name.EndsWith("burger")).ToListAsync(Ct)).ForEach(item => item.ArchivedAtUtc = DateTime.UtcNow);
            await db.SaveChangesAsync(Ct);
        });
        await InTenantAsync("sunrise", async db =>
        {
            db.MenuItems.Add(new MenuItem { Kind = MenuItemKind.Combo, Name = "Old set", BasePrice = 1m, TaxCategoryId = await db.TaxCategories.Select(category => category.Id).FirstAsync(Ct), ArchivedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync(Ct);
        });

        await SeedRows.SeedAsync(sql);

        foreach (var slug in new[] { "harbor-grill", "sunrise" })
        {
            await InTenantAsync(slug, async db =>
            {
                (await db.MenuItems.AnyAsync(item => item.Kind == MenuItemKind.Combo, Ct)).ShouldBeFalse();
                (await db.Categories.AnyAsync(category => category.Name == "Meals", Ct)).ShouldBeFalse();
            });
        }
    }

    [Fact]
    public async Task Seeding_again_keeps_edited_archived_and_added_items()
    {
        var before = await InTenantAsync("harbor-grill", async db =>
        {
            var items = await db.MenuItems.OrderBy(item => item.Name).ToListAsync(Ct);
            items[0].BasePrice = 99.99m;
            items[1].ArchivedAtUtc = DateTime.UtcNow;
            db.MenuItems.Add(new MenuItem { Name = "Added by hand", BasePrice = 1m, TaxCategoryId = items[0].TaxCategoryId });
            (await db.Categories.OrderBy(category => category.SortOrder).FirstAsync(Ct)).Name = "Renamed";
            var group = await db.ModifierGroups.OrderBy(row => row.Name).FirstAsync(Ct);
            (group.Name, group.MaxSelections) = ("Changed", 7);
            db.StoreMenuItems.Add(new() { StoreId = await db.Stores.Select(store => store.Id).FirstAsync(Ct), MenuItemId = items[2].Id, Price = 12.34m });
            await db.SaveChangesAsync(Ct);
            return (Prices: await PricesAsync(db), Others: await OthersAsync(db));
        });

        await SeedRows.SeedAsync(sql);

        (await InTenantAsync("harbor-grill", PricesAsync)).ShouldBe(before.Prices);
        (await InTenantAsync("harbor-grill", OthersAsync)).ShouldBe(before.Others);

        static async Task<List<string>> OthersAsync(DemoDbContext db) =>
        [
            .. (await db.Categories.OrderBy(category => category.Id).ToListAsync(Ct)).Select(category => category.Name),
            .. (await db.ModifierGroups.OrderBy(group => group.Id).ToListAsync(Ct)).Select(group => $"{group.Name} {group.MaxSelections}"),
            .. (await db.StoreMenuItems.OrderBy(row => row.Id).ToListAsync(Ct)).Select(row => $"{row.MenuItemId} {row.Price}"),
        ];
    }

    [Fact]
    public async Task Seeding_again_leaves_a_menu_that_was_archived_whole()
    {
        var before = await InTenantAsync("harbor-grill", async db =>
        {
            (await db.Categories.ToListAsync(Ct)).ForEach(category => category.ArchivedAtUtc = DateTime.UtcNow);
            (await db.MenuItems.ToListAsync(Ct)).ForEach(item => item.ArchivedAtUtc = DateTime.UtcNow);
            await db.SaveChangesAsync(Ct);
            return await PricesAsync(db);
        });

        await SeedRows.SeedAsync(sql);

        (await InTenantAsync("harbor-grill", PricesAsync)).ShouldBe(before);
    }

    /// <summary>Leaves both restaurants as they were seeded before combos.</summary>
    private async Task RemoveCombosAsync()
    {
        foreach (var slug in new[] { "harbor-grill", "sunrise" })
        {
            await InTenantAsync(slug, async db =>
            {
                var combo = await db.MenuItems.Where(item => item.Kind == MenuItemKind.Combo).Select(item => item.Id).SingleAsync(Ct);
                var groups = await db.MenuItemModifierGroups.Where(link => link.MenuItemId == combo).Select(link => link.ModifierGroupId).ToListAsync(Ct);
                var category = await db.CategoryItems.Where(link => link.MenuItemId == combo).Select(link => link.CategoryId).SingleAsync(Ct);
                await db.MenuItemModifierGroups.Where(link => link.MenuItemId == combo).ExecuteDeleteAsync(Ct);
                await db.ModifierOptions.Where(option => groups.Contains(option.ModifierGroupId)).ExecuteDeleteAsync(Ct);
                await db.ModifierGroups.Where(group => groups.Contains(group.Id)).ExecuteDeleteAsync(Ct);
                await db.CategoryItems.Where(link => link.MenuItemId == combo).ExecuteDeleteAsync(Ct);
                await db.Categories.Where(row => row.Id == category).ExecuteDeleteAsync(Ct);
                await db.MenuItems.Where(item => item.MealUpgradeComboId == combo).ExecuteUpdateAsync(set => set.SetProperty(item => item.MealUpgradeComboId, (Guid?)null), Ct);
                await db.MenuItems.Where(item => item.Id == combo).ExecuteDeleteAsync(Ct);
            });
        }
    }

    private static Task<List<string>> PricesAsync(DemoDbContext db) => db.MenuItems.IncludeArchived()
        .OrderBy(item => item.Name)
        .Select(item => $"{item.Name} {item.BasePrice} {item.ArchivedAtUtc != null}")
        .ToListAsync(Ct);

    private async Task<T> InTenantAsync<T>(string slug, Func<DemoDbContext, Task<T>> work)
    {
        var tenantId = await SeedRows.TenantIdAsync(sql, slug);
        await using var services = SeedRows.Services(sql);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("test"));
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private async Task InTenantAsync(string slug, Func<DemoDbContext, Task> work) => await InTenantAsync(slug, async db =>
    {
        await work(db);
        return true;
    });
}
