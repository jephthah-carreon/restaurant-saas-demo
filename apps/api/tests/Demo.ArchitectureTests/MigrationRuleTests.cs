using System.Text.RegularExpressions;

namespace Demo.ArchitectureTests;

public sealed partial class MigrationRuleTests
{
    [Fact]
    public void Only_the_edition_aware_generator_writes_online_or_resumable_index_options()
    {
        FilesSettingIndexOptions(RepositoryPaths.SourceDirectory)
            .Where(file => file != "Demo.Data/Migrating/EditionAwareMigrationsSqlGenerator.cs")
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_index_option_rule_sees_online_written_by_hand()
    {
        FilesSettingIndexOptions(Path.Combine(RepositoryPaths.SourceDirectory, "..", "tests"))
            .ShouldContain("Demo.UnitTests/Data/EditionAwareMigrationsTests.cs");
    }

    private static List<string> FilesSettingIndexOptions(string directory) =>
        [.. Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => IndexOption().IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/'))];

    [GeneratedRegex(@"\b(ONLINE|RESUMABLE)\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex IndexOption();
}
