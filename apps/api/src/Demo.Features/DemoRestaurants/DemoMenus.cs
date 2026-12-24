using Demo.Platform.Menus;
using Demo.Platform.Taxes;

namespace Demo.Features.DemoRestaurants;

/// <summary>A seeded choice in a modifier group and what it adds to the price.</summary>
public sealed record SeedOption(string Name, decimal Price = 0, bool IsDefault = false);

/// <summary>A seeded modifier group; items that name the same instance share one row.</summary>
public sealed record SeedModifierGroup(string Name, int Min, int? Max, IReadOnlyList<SeedOption> Options);

/// <summary>A seeded dish, priced in its tenant's currency; categories that name the same instance share one row.</summary>
public sealed record SeedMenuItem(
    string Name,
    string Description,
    string ImageKey,
    decimal Price,
    IReadOnlyList<SeedModifierGroup>? Modifiers = null,
    IReadOnlyList<DietaryTag>? Tags = null,
    TaxCategoryKind TaxCategory = TaxCategoryKind.PreparedFood);

/// <summary>A seeded category and its dishes, in menu order.</summary>
public sealed record SeedCategory(string Name, IReadOnlyList<SeedMenuItem> Items);

/// <summary>A seeded menu.</summary>
public sealed record SeedMenu(IReadOnlyList<SeedCategory> Categories);

/// <summary>The demo restaurants' menus. Dishes and prices are made up.</summary>
public static class DemoMenus
{
    public static SeedMenu HarborGrill { get; } = CreateHarborGrill();

    public static SeedMenu Sunrise { get; } = CreateSunrise();

    private static SeedMenu CreateHarborGrill()
    {
        SeedModifierGroup side = new("Choose a side", 1, 1, [new("Fries", IsDefault: true), new("Coleslaw"), new("Onion rings", 2.00m), new("Side salad", 1.50m)]);
        SeedModifierGroup cooked = new("How would you like it cooked?", 1, 1, [new("Medium rare"), new("Medium", IsDefault: true), new("Well done")]);
        SeedModifierGroup extras = new("Add extras", 0, 4, [new("Cheddar", 1.50m), new("Smoked bacon", 2.50m), new("Avocado", 2.00m), new("Fried egg", 1.75m)]);
        SeedModifierGroup leaveOff = new("Leave something off", 0, null, [new("No pickles"), new("No onion"), new("No sauce")]);
        SeedModifierGroup sauce = new("Choose a sauce", 1, 2, [new("Buffalo", IsDefault: true), new("Honey mustard"), new("Garlic parmesan", 0.50m)]);
        SeedModifierGroup size = new("Size", 1, 1, [new("Regular", IsDefault: true), new("Large", 1.00m)]);
        SeedModifierGroup protein = new("Add protein", 0, 1, [new("Grilled chicken", 5.00m), new("Grilled shrimp", 7.00m)]);

        SeedMenuItem burger = new("Harbor burger", "Two beef patties, cheddar, lettuce, tomato and house sauce on a toasted bun.", "burger", 14.50m, [cooked, side, extras, leaveOff]);
        SeedMenuItem fish = new("Fish and chips", "Beer-battered cod, tartar sauce and lemon.", "fish-and-chips", 17.00m);
        SeedMenuItem chowder = new("Clam chowder", "Creamy New England style, with oyster crackers.", "chowder", 8.50m);

        return new([
            new("Favorites", [burger, fish, chowder]),
            new("Starters",
            [
                chowder,
                new("Crispy calamari", "Lightly fried, with marinara and lemon aioli.", "fried-bites", 13.00m),
                new("Chicken wings", "Eight wings, tossed in your choice of sauce.", "fried-bites", 12.50m, [sauce], [DietaryTag.Spicy]),
            ]),
            new("Burgers",
            [
                burger,
                new("Smokehouse burger", "Beef patty, smoked bacon, onion rings and barbecue sauce.", "burger", 16.50m, [cooked, side, extras, leaveOff]),
                new("Garden burger", "Black bean and corn patty, avocado and chipotle mayo.", "burger", 13.50m, [side, extras, leaveOff], [DietaryTag.Vegetarian]),
            ]),
            new("Mains",
            [
                fish,
                new("Grilled salmon", "With seasonal vegetables and herb butter.", "fish", 23.00m, [side]),
                new("Caesar salad", "Romaine, parmesan and croutons.", "caesar-salad", 12.00m, [protein]),
            ]),
            new("Desserts",
            [
                new("Key lime pie", "Graham cracker crust and whipped cream.", "pie", 7.50m, Tags: [DietaryTag.Vegetarian]),
                new("Walnut brownie", "Served warm with vanilla ice cream.", "brownie", 8.00m, Tags: [DietaryTag.Vegetarian, DietaryTag.ContainsNuts]),
            ]),
            new("Drinks",
            [
                new("Fountain soda", "Cola, diet cola, lemon-lime or root beer.", "cold-drink", 3.25m, [size], [DietaryTag.Vegan]),
                new("Iced tea", "Brewed daily, sweetened or not.", "cold-drink", 3.50m, [size], [DietaryTag.Vegan]),
                new("Canned cola", "12 oz can.", "soda-can", 2.75m, Tags: [DietaryTag.Vegan], TaxCategory: TaxCategoryKind.SoftDrink),
            ]),
        ]);
    }

    private static SeedMenu CreateSunrise()
    {
        SeedModifierGroup noodles = new("Noodles", 1, 1, [new("Regular", IsDefault: true), new("Firm"), new("Gluten free", 2.50m)]);
        SeedModifierGroup heat = new("How hot?", 1, 1, [new("Mild", IsDefault: true), new("Medium"), new("Hot")]);
        SeedModifierGroup toppings = new("Extra toppings", 0, 5, [new("Soft egg", 2.50m), new("Braised pork", 5.00m), new("Nori", 1.50m), new("Sweet corn", 1.50m), new("Bamboo shoots", 2.00m)]);
        SeedModifierGroup dumplings = new("How cooked?", 1, 1, [new("Pan fried", IsDefault: true), new("Steamed")]);

        SeedMenuItem tonkotsu = new("Tonkotsu ramen", "Rich pork broth, braised pork, soft egg and spring onion.", "ramen", 19.50m, [noodles, toppings]);
        SeedMenuItem gyoza = new("Pork gyoza", "Six dumplings with soy and black vinegar.", "dumplings", 12.50m, [dumplings]);

        return new([
            new("Popular", [tonkotsu, gyoza]),
            new("Noodles",
            [
                tonkotsu,
                new("Miso mushroom ramen", "Miso broth, roasted mushrooms, corn and nori.", "noodles", 18.50m, [noodles, toppings], [DietaryTag.Vegetarian]),
                new("Spicy beef noodle soup", "Slow-cooked beef in a chilli broth.", "beef-noodles", 21.00m, [noodles, heat, toppings], [DietaryTag.Spicy]),
                new("Cold sesame noodles", "Sesame and peanut dressing with cucumber.", "noodles", 16.50m, [heat], [DietaryTag.Vegan, DietaryTag.ContainsNuts]),
            ]),
            new("Dumplings and sides",
            [
                gyoza,
                new("Vegetable dumplings", "Six dumplings with cabbage, carrot and tofu.", "dumplings", 11.50m, [dumplings], [DietaryTag.Vegan]),
                new("Chicken karaage", "Crisp fried chicken with kewpie mayonnaise.", "fried-bites", 14.00m),
                new("Edamame", "Steamed, with sea salt.", "edamame", 7.00m, Tags: [DietaryTag.Vegan, DietaryTag.GlutenFree]),
            ]),
            new("Desserts", [new("Matcha ice cream", "Two scoops.", "ice-cream", 7.50m, Tags: [DietaryTag.Vegetarian, DietaryTag.GlutenFree])]),
            new("Drinks",
            [
                new("Green tea", "Pot for one.", "tea", 4.50m, Tags: [DietaryTag.Vegan]),
                new("Canned lemonade", "330 ml can.", "lemon-soda-can", 4.50m, Tags: [DietaryTag.Vegan], TaxCategory: TaxCategoryKind.SoftDrink),
            ]),
        ]);
    }
}
