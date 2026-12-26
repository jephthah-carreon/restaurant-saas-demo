using System.Text.RegularExpressions;

namespace Demo.UnitTests.Worker;

public sealed partial class ComposeFileTests
{
    private static readonly string[] _files =
        ["docker-compose.yml", "deploy/docker-compose.static.yml", "load/docker-compose.load.yml"];

    [Fact]
    public void Every_published_port_is_for_this_machine_only()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Demo.slnx")))
        {
            folder = folder.Parent.ShouldNotBeNull();
        }

        var published = _files.SelectMany(file => Published(File.ReadAllLines(Path.Combine(folder.FullName, file)))).ToList();

        published.Count.ShouldBeGreaterThan(3);
        published.ShouldAllBe(line => LocalPort().IsMatch(line), "Write each port on its own line, as - '127.0.0.1:<port>:<port>'.");
    }

    [Theory]
    [InlineData("    ports: ['8443:8443']")]
    [InlineData("    \"ports\":\n      - '8443:8443'")]
    [InlineData("    ports:\n    - 8443:8443")]
    [InlineData("    ports:\n      -  8443:8443")]
    [InlineData("    ports:\n      - target: 8443\n        published: 8443")]
    [InlineData("    ports:\n      - '127.0.0.1:443:443' # https\n\n      - '8443:8443'\n    volumes:")]
    public void A_port_open_to_the_network_is_found_however_it_is_written(string service) =>
        Published(service.Split('\n')).ShouldContain(line => !LocalPort().IsMatch(line));

    /// <summary>Every line under a <c>ports</c> key, and what is written on the key's own line.</summary>
    private static IEnumerable<string> Published(IEnumerable<string> lines)
    {
        int? key = null;
        foreach (var line in lines.Where(line => !BlankOrComment().IsMatch(line)))
        {
            var indent = line.Length - line.TrimStart().Length;
            if (PortsKey().Match(line) is { Success: true } ports)
            {
                key = indent;
                if (ports.Groups["inline"].Length > 0)
                {
                    yield return line;
                }
            }
            else if (key is { } start && (indent > start || (indent == start && line.TrimStart().StartsWith('-'))))
            {
                yield return line;
            }
            else
            {
                key = null;
            }
        }
    }

    [GeneratedRegex(@"^\s*(#.*)?$")]
    private static partial Regex BlankOrComment();

    [GeneratedRegex(@"^\s*['""]?ports['""]?\s*:\s*(?<inline>[^#\s].*)?")]
    private static partial Regex PortsKey();

    [GeneratedRegex(@"^\s*-\s+(['""]?)127\.0\.0\.1:[^'""\s]+\1\s*(#.*)?$")]
    private static partial Regex LocalPort();
}
