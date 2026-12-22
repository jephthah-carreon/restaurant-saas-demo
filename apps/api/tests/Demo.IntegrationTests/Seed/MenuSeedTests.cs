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

    [Fact]
    public async Task Seeding_again_keeps_edited_archived_and_added_items()
    {
        var before = await InTenantAsync("harbor-grill", async db =>
        {
            var items = await db.MenuItems.OrderBy(item => item.Name).ToListAsync(Ct);
            items[0].BasePrice = 99.99m;
            items[1].ArchivedAtUtc = DateTime.UtcNow;
            db.MenuItems.Add(new MenuItem { Name = "Added by hand", BasePrice = 1m, TaxCategoryId = items[0].TaxCategoryId });
            await db.SaveChangesAsync(Ct);
            return await PricesAsync(db);
        });

        await SeedRows.SeedAsync(sql);

        (await InTenantAsync("harbor-grill", PricesAsync)).ShouldBe(before);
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
