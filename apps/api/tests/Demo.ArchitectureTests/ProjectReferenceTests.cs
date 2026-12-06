using System.Xml.Linq;

namespace Demo.ArchitectureTests;

public sealed class ProjectReferenceTests
{
    private static readonly Dictionary<string, string[]> _allowedReferences = new()
    {
        ["Demo.Api"] = ["Demo.Platform", "Demo.Features", "Demo.Data", "Demo.Integrations"],
        ["Demo.Worker"] = ["Demo.Platform", "Demo.Jobs", "Demo.Data", "Demo.Integrations"],
        ["Demo.Features"] = ["Demo.Platform", "Demo.Data"],
        ["Demo.Data"] = ["Demo.Platform"],
        ["Demo.Jobs"] = ["Demo.Platform", "Demo.Data"],
        ["Demo.Integrations"] = ["Demo.Platform", "Demo.Features"],
        ["Demo.Seed"] = ["Demo.Platform", "Demo.Data", "Demo.Features"],
        ["Demo.Platform"] = [],
    };

    public static TheoryData<string> SourceProjects => [.. _allowedReferences.Keys];

    [Fact]
    public void Every_source_project_is_in_the_reference_table()
    {
        var projects = Directory.GetDirectories(RepositoryPaths.SourceDirectory)
            .SelectMany(folder => Directory.GetFiles(folder, "*.csproj"))
            .Select(Path.GetFileNameWithoutExtension);

        projects.ShouldBe(_allowedReferences.Keys, ignoreOrder: true);
    }

    [Theory]
    [MemberData(nameof(SourceProjects))]
    public void Source_project_references_only_allowed_projects(string project)
    {
        var projectFile = Path.Combine(RepositoryPaths.SourceDirectory, project, $"{project}.csproj");
        var references = XDocument.Load(projectFile)
            .Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(
                ((string?)reference.Attribute("Include") ?? string.Empty).Replace('\\', '/')));

        references.Except(_allowedReferences[project]).ShouldBeEmpty($"{project} references a project outside its allowed list");
    }
}
