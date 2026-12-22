using System.Xml.Linq;
using Demo.Platform.Menus;

namespace Demo.UnitTests.Menus;

/// <summary>The preset images are files served beside uploaded ones, so the list in code has to match them.</summary>
public sealed class PresetImagesTests
{
    private static readonly string _root = RepositoryRoot();

    private static readonly string _files = Path.Combine(_root, "deploy", "media");

    [Fact]
    public void Every_image_has_its_file_and_every_file_its_image()
    {
        var files = Directory.GetFiles(Path.Combine(_files, "presets", "v1")).Select(file => Path.GetFileName(file));

        files.ShouldBe(PresetImages.All.Select(image => Path.GetFileName(image.Path)), ignoreOrder: true);
        PresetImages.All.Select(image => image.Name).ShouldBeUnique();
        PresetImages.All.ShouldAllBe(image => image.Key.Length <= MenuItem.MaxPresetImageKeyLength);
    }

    [Fact]
    public void Every_file_is_a_plain_drawing_of_the_stated_size()
    {
        foreach (var image in PresetImages.All)
        {
            var svg = XDocument.Load(Path.Combine(_files, image.Path)).Root!;

            ((int?)svg.Attribute("width"), (int?)svg.Attribute("height")).ShouldBe((PresetImages.Width, PresetImages.Height), image.Key);
            svg.DescendantsAndSelf().Select(node => node.Name.LocalName).Distinct()
                .ShouldBeSubsetOf(["svg", "g", "rect", "circle", "ellipse", "path"], image.Key);
        }
    }

    [Fact]
    public void Every_image_is_credited()
    {
        var credits = File.ReadAllText(Path.Combine(_root, "CREDITS.md"));

        PresetImages.All.ShouldAllBe(image => credits.Contains($"| `{image.Key}` "));
    }

    [Fact]
    public void Every_preset_dish_has_an_image() => PresetDishes.All.ShouldAllBe(dish => PresetImages.Has(dish.ImageKey));

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Demo.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Demo.slnx was not found above the test output directory.");
        }

        return directory.FullName;
    }
}
