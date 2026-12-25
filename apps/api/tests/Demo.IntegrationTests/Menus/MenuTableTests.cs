using Demo.Data;
using Demo.Data.Menus;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Menus;

/// <summary>The menu tables as the tenant API login sees them (D9.3).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MenuTableTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int ConstraintViolation = 547;

    private ServiceProvider _services = null!;
    private Guid _tenantA;
    private Guid _tenantB;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _services = sql.CreateServices(TimeProvider.System);
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "menu-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "menu-b");
        await InTenantAsync(_tenantA, db => db.ProvisionMenuAsync(Ct));
        await InTenantAsync(_tenantB, db => db.ProvisionMenuAsync(Ct));
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    [Fact]
    public async Task A_new_tenant_gets_one_main_menu_and_its_tax_categories_once()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionMenuAsync(Ct));

        (await InTenantAsync(_tenantA, db => db.Menus.Select(menu => menu.Name).ToListAsync(Ct))).ShouldBe(["Main"]);
        (await InTenantAsync(_tenantA, db => db.TaxCategories.Select(category => category.Kind).ToListAsync(Ct)))
            .ShouldBe([TaxCategoryKind.PreparedFood, TaxCategoryKind.SoftDrink, TaxCategoryKind.NonTaxable], ignoreOrder: true);
    }

    [Fact]
    public async Task A_tenant_sees_only_its_own_menu()
    {
        await AddItemAsync(_tenantA, "Chowder");
        await AddItemAsync(_tenantB, "Ramen");

        (await InTenantAsync(_tenantA, db => db.MenuItems.Select(item => item.Name).ToListAsync(Ct))).ShouldBe(["Chowder"]);
    }

    [Fact]
    public async Task An_item_can_sit_in_several_categories_and_a_modifier_group_on_several_items()
    {
        var burger = await AddItemAsync(_tenantA, "Burger");
        var fish = await AddItemAsync(_tenantA, "Fish and chips");

        await InTenantAsync(_tenantA, async db =>
        {
            var menuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct);
            var favourites = new Category { MenuId = menuId, Name = "Favorites" };
            var mains = new Category { MenuId = menuId, Name = "Mains", SortOrder = 1 };
            var sides = new ModifierGroup { Name = "Choose a side", MinSelections = 1, MaxSelections = 1 };
            db.AddRange(favourites, mains, sides);
            db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = sides.Id, Name = "Fries", IsDefault = true });
            db.CategoryItems.AddRange(
                new CategoryItem { CategoryId = favourites.Id, MenuItemId = burger },
                new CategoryItem { CategoryId = mains.Id, MenuItemId = burger });
            db.MenuItemModifierGroups.AddRange(
                new MenuItemModifierGroup { MenuItemId = burger, ModifierGroupId = sides.Id },
                new MenuItemModifierGroup { MenuItemId = fish, ModifierGroupId = sides.Id, MaxSelections = 2 });
            await db.SaveChangesAsync(Ct);
        });

        (await InTenantAsync(_tenantA, db => db.CategoryItems.CountAsync(link => link.MenuItemId == burger, Ct))).ShouldBe(2);
        (await InTenantAsync(_tenantA, db => db.MenuItemModifierGroups.CountAsync(Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task An_item_cannot_be_put_in_another_tenants_category()
    {
        var item = await AddItemAsync(_tenantA, "Chowder");
        var foreignCategory = await InTenantAsync(_tenantB, async db =>
        {
            var category = new Category { MenuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct), Name = "Noodles" };
            db.Categories.Add(category);
            await db.SaveChangesAsync(Ct);
            return category.Id;
        });

        await ShouldBreakAConstraintAsync(db => db.CategoryItems.Add(new CategoryItem { CategoryId = foreignCategory, MenuItemId = item }));
    }

    [Fact]
    public async Task An_item_cannot_be_offered_as_another_tenants_meal_nor_a_combo_as_any()
    {
        var foreignItem = await AddItemAsync(_tenantB, "Ramen set");
        var ownItem = await AddItemAsync(_tenantA, "Chowder set");
        var taxCategoryId = await PreparedFoodAsync(_tenantA);

        await ShouldBreakAConstraintAsync(db => db.MenuItems.Add(Item(MenuItemKind.Standard, foreignItem)));
        await ShouldBreakAConstraintAsync(db => db.MenuItems.Add(Item(MenuItemKind.Combo, ownItem)));

        MenuItem Item(MenuItemKind kind, Guid mealId) =>
            new() { Kind = kind, Name = "Chowder", BasePrice = 9m, TaxCategoryId = taxCategoryId, MealUpgradeComboId = mealId };
    }

    [Fact]
    public async Task An_option_cannot_stand_for_another_tenants_item_or_have_two_tax_categories()
    {
        var foreignItem = await AddItemAsync(_tenantB, "Ramen");
        var ownItem = await AddItemAsync(_tenantA, "Chowder");
        var taxCategoryId = await PreparedFoodAsync(_tenantA);

        await ShouldBreakAConstraintAsync(db => Add(db, new() { Name = "Ramen", LinkedMenuItemId = foreignItem }));
        await ShouldBreakAConstraintAsync(db => Add(db, new() { Name = "Chowder", LinkedMenuItemId = ownItem, TaxCategoryId = taxCategoryId }));

        static void Add(DemoDbContext db, ModifierOption option)
        {
            var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Main" }).Entity;
            db.ModifierOptions.Add(new ModifierOption
            {
                ModifierGroupId = group.Id,
                Name = option.Name,
                LinkedMenuItemId = option.LinkedMenuItemId,
                TaxCategoryId = option.TaxCategoryId,
            });
        }
    }

    [Fact]
    public async Task An_archived_item_is_hidden_and_kept()
    {
        var id = await AddItemAsync(_tenantA, "Chowder");

        await InTenantAsync(_tenantA, async db =>
        {
            (await db.MenuItems.SingleAsync(item => item.Id == id, Ct)).ArchivedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(Ct);
        });

        (await InTenantAsync(_tenantA, db => db.MenuItems.AnyAsync(Ct))).ShouldBeFalse();
        (await InTenantAsync(_tenantA, db => db.MenuItems.IncludeArchived().AnyAsync(Ct))).ShouldBeTrue();
    }

    [Fact]
    public async Task A_price_change_is_audited_with_the_old_and_new_price()
    {
        var id = await AddItemAsync(_tenantA, "Chowder");

        await InTenantAsync(_tenantA, async db =>
        {
            (await db.MenuItems.SingleAsync(item => item.Id == id, Ct)).BasePrice = 8.25m;
            await db.SaveChangesAsync(Ct);
        });

        var entry = await InTenantAsync(_tenantA, db => db.AuditLog.SingleAsync(entry => entry.Action == "menuItem.updated", Ct));
        entry.EntityKey.ShouldBe(id.ToString());
        entry.Changes.ShouldBe("""[{"field":"BasePrice","before":7.50,"after":8.25}]""");
    }

    [Fact]
    public async Task Dietary_tags_are_stored_by_name()
    {
        var id = await AddItemAsync(_tenantA, "Chowder", DietaryTag.GlutenFree, DietaryTag.Spicy);

        (await InTenantAsync(_tenantA, db => db.MenuItems.Where(item => item.DietaryTags.Contains(DietaryTag.Spicy)).Select(item => item.Id).SingleAsync(Ct)))
            .ShouldBe(id);
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new SqlCommand("SELECT DietaryTags FROM app.MenuItem", connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe("""["GlutenFree","Spicy"]""");
    }

    [Fact]
    public async Task Negative_prices_and_impossible_choice_counts_are_refused()
    {
        var taxCategoryId = await PreparedFoodAsync(_tenantA);

        await ShouldBreakAConstraintAsync(db => db.MenuItems.Add(new MenuItem { Name = "Free money", BasePrice = -1m, TaxCategoryId = taxCategoryId }));
        await ShouldBreakAConstraintAsync(db => db.ModifierGroups.Add(new ModifierGroup { Name = "Sides", MinSelections = 2, MaxSelections = 1 }));
        await ShouldBreakAConstraintAsync(db => db.ModifierGroups.Add(new ModifierGroup { Name = "Sides", MinSelections = -1 }));
        await ShouldBreakAConstraintAsync(db => db.ModifierGroups.Add(new ModifierGroup { Name = "Sides", FreeSelections = -1 }));
    }

    [Fact]
    public async Task Negative_option_prices_and_impossible_limits_on_an_item_are_refused()
    {
        var itemId = await AddItemAsync(_tenantA, "Burger");
        var groupId = await InTenantAsync(_tenantA, async db =>
        {
            var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Sides" }).Entity;
            await db.SaveChangesAsync(Ct);
            return group.Id;
        });

        await ShouldBreakAConstraintAsync(db => db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = groupId, Name = "Fries", PriceDelta = -1m }));
        await ShouldBreakAConstraintAsync(db => db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = itemId, ModifierGroupId = groupId, MinSelections = -1 }));
        await ShouldBreakAConstraintAsync(db => db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = itemId, ModifierGroupId = groupId, MinSelections = 2, MaxSelections = 1 }));
    }

    [Fact]
    public async Task Impossible_store_prices_and_sold_out_rows_are_refused()
    {
        await TenantRows.AddStoreAsync(sql, _tenantA, "main");
        var storeId = await InTenantAsync(_tenantA, db => db.Stores.Select(store => store.Id).SingleAsync(Ct));
        var itemId = await AddItemAsync(_tenantA, "Burger");
        var foreignItem = await AddItemAsync(_tenantB, "Ramen");
        var optionId = await InTenantAsync(_tenantA, async db =>
        {
            var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Sides" }).Entity;
            var option = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = group.Id, Name = "Fries" }).Entity;
            await db.SaveChangesAsync(Ct);
            return option.Id;
        });

        await ShouldBreakAConstraintAsync(db => db.StoreMenuItems.Add(new StoreMenuItem { StoreId = storeId, MenuItemId = itemId, Price = -1m }));
        await ShouldBreakAConstraintAsync(db => db.StoreMenuItems.Add(new StoreMenuItem { StoreId = storeId, MenuItemId = foreignItem }));
        await ShouldBreakAConstraintAsync(db => db.StoreModifierOptions.Add(new StoreModifierOption { StoreId = storeId, ModifierOptionId = optionId, PriceDelta = -1m }));
        await ShouldBreakAConstraintAsync(db => db.StoreSoldOuts.Add(new StoreSoldOut { StoreId = storeId }));
        await ShouldBreakAConstraintAsync(db => db.StoreSoldOuts.Add(new StoreSoldOut { StoreId = storeId, MenuItemId = itemId, ModifierOptionId = optionId }));
    }

    private Task<Guid> PreparedFoodAsync(Guid tenantId) => InTenantAsync(tenantId, db => db.TaxCategories
        .Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct));

    private async Task<Guid> AddItemAsync(Guid tenantId, string name, params DietaryTag[] tags)
    {
        var taxCategoryId = await PreparedFoodAsync(tenantId);
        return await InTenantAsync(tenantId, async db =>
        {
            var item = new MenuItem { Name = name, BasePrice = 7.50m, TaxCategoryId = taxCategoryId, DietaryTags = [.. tags] };
            db.MenuItems.Add(item);
            await db.SaveChangesAsync(Ct);
            return item.Id;
        });
    }

    private async Task ShouldBreakAConstraintAsync(Action<DemoDbContext> add)
    {
        var error = await Should.ThrowAsync<DbUpdateException>(() => InTenantAsync(_tenantA, db =>
        {
            add(db);
            return db.SaveChangesAsync(Ct);
        }));
        error.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(ConstraintViolation);
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private async Task InTenantAsync(Guid tenantId, Func<DemoDbContext, Task> work) => await InTenantAsync(tenantId, async db =>
    {
        await work(db);
        return true;
    });
}
