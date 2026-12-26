using System.Text.RegularExpressions;

namespace Demo.UnitTests.Worker;

public sealed partial class ComposeFileTests
{
    [Fact]
    public void Every_published_port_is_for_this_machine_only()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Demo.slnx")))
        {
            folder = folder.Parent.ShouldNotBeNull();
        }

        var ports = PublishedPorts().Matches(File.ReadAllText(Path.Combine(folder.FullName, "docker-compose.yml")))
            .SelectMany(match => match.Groups["port"].Captures.Select(port => port.Value))
            .ToList();

        ports.Count.ShouldBeGreaterThan(3);
        ports.ShouldAllBe(port => port.StartsWith("127.0.0.1:", StringComparison.Ordinal));
    }

    [GeneratedRegex(@"^    ports:\r?\n(      - '?(?<port>[^'\r\n]+)'?\r?\n)+", RegexOptions.Multiline)]
    private static partial Regex PublishedPorts();
}
