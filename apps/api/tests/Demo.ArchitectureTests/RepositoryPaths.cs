namespace Demo.ArchitectureTests;

internal static class RepositoryPaths
{
    public static string SourceDirectory { get; } = Path.Combine(FindRoot(), "apps", "api", "src");

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Demo.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Demo.slnx was not found above the test output directory.");
    }
}
