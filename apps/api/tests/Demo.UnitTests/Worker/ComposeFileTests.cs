using System.Text.RegularExpressions;

namespace Demo.UnitTests.Worker;

public sealed partial class ComposeFileTests
{
    private static readonly string[] _files = ["docker-compose.yml", "deploy/docker-compose.static.yml"];

    [Fact]
    public void Every_published_port_is_for_this_machine_only()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Demo.slnx")))
        {
            folder = folder.Parent.ShouldNotBeNull();
        }

        var compose = string.Join('\n', _files.Select(file => File.ReadAllText(Path.Combine(folder.FullName, file))));
        var lists = PublishedPorts().Matches(compose);
        var ports = lists.SelectMany(match => match.Groups["port"].Captures.Select(port => port.Value)).ToList();

        lists.Count.ShouldBe(PortsKey().Count(compose), "Write ports as a list, one a line, so this test can read them.");
        ports.Count.ShouldBeGreaterThan(3);
        ports.ShouldAllBe(port => port.StartsWith("127.0.0.1:", StringComparison.Ordinal));
    }

    [GeneratedRegex(@"^    ports:\r?\n(?: *#.*\r?\n|      - ['""]?(?<port>[^'""\r\n]+)['""]?\r?\n)+", RegexOptions.Multiline)]
    private static partial Regex PublishedPorts();

    [GeneratedRegex("^ *ports:", RegexOptions.Multiline)]
    private static partial Regex PortsKey();
}
