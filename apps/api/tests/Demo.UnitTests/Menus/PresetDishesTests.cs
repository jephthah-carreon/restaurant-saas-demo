using Demo.Platform.Menus;
using Demo.Platform.Taxes;

namespace Demo.UnitTests.Menus;

/// <summary>The dishes a shared demo restaurant can add to its menu (D21.1).</summary>
public sealed class PresetDishesTests
{
    [Fact]
    public void There_are_about_40_and_each_is_its_own_dish()
    {
        PresetDishes.All.Count.ShouldBeInRange(38, 45);
        PresetDishes.All.Select(dish => dish.Key).ShouldBeUnique();
        PresetDishes.All.Select(dish => dish.Name.ToUpperInvariant()).ShouldBeUnique();
    }

    [Fact]
    public void Each_fits_a_menu_item()
    {
        foreach (var dish in PresetDishes.All)
        {
            dish.Key.ShouldMatch("^[a-z]+(-[a-z]+)*$");
            dish.Name.Length.ShouldBeInRange(1, MenuItem.MaxNameLength, dish.Key);
            dish.Description.Length.ShouldBeInRange(1, MenuItem.MaxDescriptionLength, dish.Key);
            dish.SuggestedPrice.ShouldBeInRange(1m, 50m, dish.Key);
            decimal.Round(dish.SuggestedPrice, 2).ShouldBe(dish.SuggestedPrice, dish.Key);
            dish.DietaryTags.SequenceEqual(dish.DietaryTags.Distinct().Order()).ShouldBeTrue(dish.Key);
        }
    }

    [Fact]
    public void They_cover_both_kinds_of_tax()
    {
        PresetDishes.All.Select(dish => dish.TaxCategory).Distinct().Order().ShouldBe([TaxCategoryKind.PreparedFood, TaxCategoryKind.SoftDrink]);
    }
}
