using Demo.Platform.Taxes;

namespace Demo.Platform.Menus;

/// <summary>
/// A dish any restaurant can add to its menu as it is. Its key names it in requests, and its suggested price is the same
/// number in every currency.
/// </summary>
public sealed record PresetDish(
    string Key,
    string Name,
    string Description,
    decimal SuggestedPrice,
    IReadOnlyList<DietaryTag> DietaryTags,
    TaxCategoryKind TaxCategory = TaxCategoryKind.PreparedFood);

/// <summary>The dishes a shared demo restaurant adds items from, since it can't write its own text (D21.1).</summary>
public static class PresetDishes
{
    public static IReadOnlyList<PresetDish> All { get; } =
    [
        new("tomato-soup", "Roasted tomato soup", "With basil oil and toasted sourdough.", 8.00m, [DietaryTag.Vegetarian]),
        new("garlic-bread", "Garlic bread", "Toasted baguette with garlic butter and parsley.", 6.50m, [DietaryTag.Vegetarian]),
        new("bruschetta", "Tomato bruschetta", "Ripe tomato, basil and olive oil on grilled bread.", 9.00m, [DietaryTag.Vegan]),
        new("loaded-nachos", "Loaded nachos", "Tortilla chips, cheese, beans, salsa and sour cream.", 13.00m, [DietaryTag.Vegetarian]),
        new("mozzarella-sticks", "Mozzarella sticks", "Six, breaded and fried, with marinara.", 9.50m, [DietaryTag.Vegetarian]),
        new("spring-rolls", "Vegetable spring rolls", "Four crisp rolls with sweet chilli sauce.", 8.50m, [DietaryTag.Vegan]),
        new("hummus-plate", "Hummus and flatbread", "Smooth chickpea hummus with warm flatbread.", 9.00m, [DietaryTag.Vegan]),
        new("shrimp-cocktail", "Shrimp cocktail", "Chilled shrimp with cocktail sauce and lemon.", 14.00m, []),
        new("greek-salad", "Greek salad", "Tomato, cucumber, olives, red onion and feta.", 12.00m, [DietaryTag.Vegetarian, DietaryTag.GlutenFree]),
        new("cobb-salad", "Cobb salad", "Chicken, bacon, egg, avocado and blue cheese.", 15.00m, []),
        new("quinoa-bowl", "Quinoa bowl", "Quinoa, roasted vegetables, chickpeas and tahini.", 14.00m, [DietaryTag.Vegan]),
        new("cheeseburger", "Classic cheeseburger", "Beef patty, American cheese, pickles and mustard.", 13.00m, []),
        new("mushroom-burger", "Mushroom Swiss burger", "Beef patty, roasted mushrooms and Swiss cheese.", 15.00m, []),
        new("fried-chicken-sandwich", "Fried chicken sandwich", "Buttermilk chicken, slaw and spicy mayo.", 14.00m, [DietaryTag.Spicy]),
        new("club-sandwich", "Club sandwich", "Turkey, bacon, lettuce and tomato on toast.", 14.00m, []),
        new("grilled-cheese", "Grilled cheese", "Cheddar and mozzarella on sourdough.", 10.50m, [DietaryTag.Vegetarian]),
        new("falafel-wrap", "Falafel wrap", "Falafel, pickled cabbage and tahini in flatbread.", 12.50m, [DietaryTag.Vegan]),
        new("fish-tacos", "Fish tacos", "Three tacos with cabbage, lime and chipotle crema.", 15.50m, [DietaryTag.Spicy]),
        new("bean-burrito", "Black bean burrito", "Black beans, rice, corn salsa and guacamole.", 12.00m, [DietaryTag.Vegan]),
        new("margherita-pizza", "Margherita pizza", "Tomato, mozzarella and basil.", 15.00m, [DietaryTag.Vegetarian]),
        new("pepperoni-pizza", "Pepperoni pizza", "Tomato, mozzarella and pepperoni.", 17.00m, []),
        new("spaghetti-bolognese", "Spaghetti Bolognese", "Slow-cooked beef and tomato sauce with parmesan.", 17.00m, []),
        new("penne-arrabbiata", "Penne arrabbiata", "Tomato, garlic and red chilli.", 14.50m, [DietaryTag.Vegan, DietaryTag.Spicy]),
        new("mac-and-cheese", "Mac and cheese", "Baked with cheddar and a crumb topping.", 13.00m, [DietaryTag.Vegetarian]),
        new("pad-thai", "Chicken pad thai", "Rice noodles, egg, bean sprouts and peanuts.", 16.50m, [DietaryTag.ContainsNuts]),
        new("green-curry", "Thai green curry", "Chicken, green beans and coconut milk with rice.", 17.50m, [DietaryTag.Spicy]),
        new("butter-chicken", "Butter chicken", "Tomato and cream sauce with basmati rice.", 18.00m, []),
        new("chickpea-curry", "Chickpea curry", "Chickpeas, spinach and tomato with basmati rice.", 15.00m, [DietaryTag.Vegan]),
        new("roast-chicken", "Half roast chicken", "With roast potatoes and gravy.", 21.00m, []),
        new("steak-frites", "Steak frites", "Sirloin with fries and peppercorn sauce.", 28.00m, []),
        new("barbecue-ribs", "Barbecue ribs", "Slow-cooked pork ribs with slaw and corn.", 25.00m, []),
        new("sweet-potato-fries", "Sweet potato fries", "With chipotle mayo.", 7.00m, [DietaryTag.Vegetarian]),
        new("steamed-rice", "Steamed rice", "Jasmine rice.", 3.50m, [DietaryTag.Vegan, DietaryTag.GlutenFree]),
        new("cheesecake", "Baked cheesecake", "With berry sauce.", 8.50m, [DietaryTag.Vegetarian]),
        new("apple-pie", "Apple pie", "Served warm with vanilla ice cream.", 8.00m, [DietaryTag.Vegetarian]),
        new("tiramisu", "Tiramisu", "Coffee-soaked sponge, mascarpone and cocoa.", 9.00m, [DietaryTag.Vegetarian]),
        new("fruit-salad", "Fruit salad", "Seasonal fruit with mint.", 7.00m, [DietaryTag.Vegan, DietaryTag.GlutenFree]),
        new("hot-coffee", "Filter coffee", "Freshly brewed.", 3.50m, [DietaryTag.Vegan, DietaryTag.GlutenFree]),
        new("hot-chocolate", "Hot chocolate", "With whipped cream.", 4.50m, [DietaryTag.Vegetarian]),
        new("bottled-ginger-beer", "Bottled ginger beer", "Non-alcoholic, served cold.", 4.00m, [DietaryTag.Vegan], TaxCategoryKind.SoftDrink),
        new("canned-orange-soda", "Canned orange soda", "Served cold.", 3.00m, [DietaryTag.Vegan], TaxCategoryKind.SoftDrink),
    ];
}
