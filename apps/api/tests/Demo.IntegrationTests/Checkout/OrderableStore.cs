using System.Globalization;
using Demo.Data;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests.Checkout;

/// <summary>A store in Austin that is always open and sells one burger: 16.78 USD with its tax, one order to each pickup time.</summary>
internal static class OrderableStore
{
    public const string Slug = "austin";

    public const string TwinSlug = "austin-2";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Adds it to the scope's tenant, which needs its menu first, and gives the burger's id.</summary>
    public static async Task<Guid> AddAsync(DemoDbContext db)
    {
        // Midday wherever the test runs, so today has pickup times left.
        var hours = 12 - DateTime.UtcNow.Hour;
        var store = db.Stores.Add(new Store
        {
            Slug = "austin",
            Name = "Austin",
            TimeZone = hours == 0 ? "Etc/GMT" : string.Create(CultureInfo.InvariantCulture, $"Etc/GMT{-hours:+0;-0}"),
            TaxMarket = Market.US,
        }).Entity;
        var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
        var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
        var burger = db.MenuItems.Add(new MenuItem { Name = "Burger", BasePrice = 15.50m, TaxCategoryId = food }).Entity;
        db.CategoryItems.Add(new CategoryItem { CategoryId = mains.Id, MenuItemId = burger.Id });
        db.StoreMenuItems.Add(new StoreMenuItem { StoreId = store.Id, MenuItemId = burger.Id });
        db.StoreOpeningPeriods.AddRange(Enum.GetValues<DayOfWeek>().Select(day =>
            new StoreOpeningPeriod { StoreId = store.Id, Day = day, OpensAt = new(0, 0), ClosesAt = new(0, 0) }));
        db.TaxProfiles.Add(TaxPresets.Austin.ProfileFor(store.Id));
        db.TaxComponents.AddRange(TaxPresets.Austin.ComponentsFor(store.Id));
        db.StorePaymentSettings.Add(new StorePaymentSettings { StoreId = store.Id, DeliveryFeeMinor = 499 });
        db.StoreOrderingSettings.Add(new StoreOrderingSettings { StoreId = store.Id, WebDelivery = true, OrdersPerSlot = 1 });
        await db.SaveChangesAsync(Ct);
        return burger.Id;
    }

    /// <summary>
    /// Adds a meal for 15.00, or 16.24 with its tax: the burger, which can come without pickles, and a cola that sells for
    /// 3.00. The burger's share of its price is 12.57 and the cola's 2.43.
    /// </summary>
    public static async Task<OrderableMeal> AddMealAsync(DemoDbContext db)
    {
        var kinds = await db.TaxCategories.ToDictionaryAsync(category => category.Kind, category => category.Id, Ct);
        var burger = await db.MenuItems.SingleAsync(item => item.Name == "Burger", Ct);
        var cola = db.MenuItems.Add(new MenuItem { Name = "Cola", BasePrice = 3m, TaxCategoryId = kinds[TaxCategoryKind.SoftDrink] }).Entity;
        var meal = db.MenuItems.Add(new MenuItem { Kind = MenuItemKind.Combo, Name = "Burger meal", BasePrice = 15m, TaxCategoryId = kinds[TaxCategoryKind.PreparedFood] }).Entity;
        db.CategoryItems.Add(new CategoryItem { CategoryId = await db.Categories.Select(category => category.Id).SingleAsync(Ct), MenuItemId = meal.Id, SortOrder = 1 });
        var ids = new OrderableMeal(meal.Id, cola.Id, Offer(meal.Id, 0, "Burger", burger.Id), Offer(meal.Id, 1, "Cola", cola.Id), Offer(burger.Id, 0, "No pickles", null));
        await db.SaveChangesAsync(Ct);
        return ids;

        Guid Offer(Guid itemId, int place, string name, Guid? linkedItemId)
        {
            var group = db.ModifierGroups.Add(new ModifierGroup { Name = name, MinSelections = linkedItemId is null ? 0 : 1, MaxSelections = 1 }).Entity;
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = itemId, ModifierGroupId = group.Id, SortOrder = place });
            return db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = group.Id, Name = name, LinkedMenuItemId = linkedItemId }).Entity.Id;
        }
    }

    /// <summary>Adds a second store just like it, which sells the same burger.</summary>
    public static async Task<Guid> AddTwinAsync(DemoDbContext db)
    {
        var first = await db.Stores.SingleAsync(store => store.Slug == Slug, Ct);
        var twin = db.Stores.Add(new Store { Slug = TwinSlug, Name = "Austin 2", TimeZone = first.TimeZone, TaxMarket = first.TaxMarket }).Entity;
        db.StoreMenuItems.Add(new StoreMenuItem { StoreId = twin.Id, MenuItemId = await db.MenuItems.Select(item => item.Id).SingleAsync(Ct) });
        db.StoreOpeningPeriods.AddRange(Enum.GetValues<DayOfWeek>().Select(day =>
            new StoreOpeningPeriod { StoreId = twin.Id, Day = day, OpensAt = new(0, 0), ClosesAt = new(0, 0) }));
        db.TaxProfiles.Add(TaxPresets.Austin.ProfileFor(twin.Id));
        db.TaxComponents.AddRange(TaxPresets.Austin.ComponentsFor(twin.Id));
        await db.SaveChangesAsync(Ct);
        return twin.Id;
    }
}

/// <param name="Id">The combo.</param>
/// <param name="ColaId">The cola by itself.</param>
/// <param name="Burger">The option that stands for the burger.</param>
/// <param name="Cola">The option that stands for the cola.</param>
/// <param name="NoPickles">The burger's own choice.</param>
internal sealed record OrderableMeal(Guid Id, Guid ColaId, Guid Burger, Guid Cola, Guid NoPickles)
{
    /// <summary>A cart line with the meal, its burger without pickles.</summary>
    public object Line(int quantity = 1) =>
        new { menuItemId = Id, quantity, optionIds = new[] { Burger, Cola }, parts = new[] { new { optionId = Burger, optionIds = new[] { NoPickles } } } };
}
