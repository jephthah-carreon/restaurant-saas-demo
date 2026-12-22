namespace Demo.Platform.Menus;

/// <summary>A ready-made image any restaurant can show for an item. Its key names it in requests and is stored on the item.</summary>
public sealed record PresetImage(string Key, string Name)
{
    /// <summary>Where the image host serves it. The files are cached for good, so a changed drawing goes in a new folder.</summary>
    public string Path => PathOf(Key);

    public static string PathOf(string key) => $"presets/v1/{key}.svg";
}

/// <summary>The images in <c>deploy/media/presets</c>, credited in <c>CREDITS.md</c>.</summary>
public static class PresetImages
{
    public const int Width = 1200;

    public const int Height = 900;

    public static IReadOnlyList<PresetImage> All { get; } =
    [
        new("burger", "Burger"),
        new("chicken-burger", "Chicken burger"),
        new("sandwich", "Sandwich"),
        new("grilled-cheese", "Grilled cheese"),
        new("wrap", "Wrap"),
        new("tacos", "Tacos"),
        new("pizza", "Pizza"),
        new("pepperoni-pizza", "Pepperoni pizza"),
        new("pasta", "Spaghetti with meat sauce"),
        new("tomato-pasta", "Tomato pasta"),
        new("mac-and-cheese", "Mac and cheese"),
        new("ramen", "Ramen"),
        new("beef-noodles", "Beef noodle soup"),
        new("noodles", "Noodles"),
        new("curry", "Curry with rice"),
        new("chickpea-curry", "Chickpea curry with rice"),
        new("rice", "Rice"),
        new("grain-bowl", "Grain bowl"),
        new("salad", "Salad"),
        new("caesar-salad", "Caesar salad"),
        new("cobb-salad", "Cobb salad"),
        new("soup", "Tomato soup"),
        new("chowder", "Chowder"),
        new("steak", "Steak and fries"),
        new("ribs", "Ribs"),
        new("chicken", "Roast chicken"),
        new("fish", "Grilled fish"),
        new("fish-and-chips", "Fish and chips"),
        new("shrimp", "Shrimp"),
        new("dumplings", "Dumplings"),
        new("fried-bites", "Fried bites with sauce"),
        new("fried-sticks", "Fried sticks with sauce"),
        new("nachos", "Nachos"),
        new("fries-side", "Fries"),
        new("bread", "Tomato bruschetta"),
        new("garlic-bread", "Garlic bread"),
        new("dip", "Dip with flatbread"),
        new("edamame", "Edamame"),
        new("pie", "Pie"),
        new("cake", "Cheesecake"),
        new("tiramisu", "Tiramisu"),
        new("brownie", "Brownie"),
        new("ice-cream", "Ice cream"),
        new("fruit", "Fruit"),
        new("hot-drink", "Coffee"),
        new("hot-chocolate", "Hot chocolate"),
        new("tea", "Tea"),
        new("cold-drink", "Cold drink"),
        new("soda-can", "Canned soda"),
        new("fruit-soda-can", "Canned orange soda"),
        new("lemon-soda-can", "Canned lemonade"),
        new("glass-bottle", "Bottled drink"),
    ];

    public static bool Has(string key) => All.Any(image => image.Key == key);
}
