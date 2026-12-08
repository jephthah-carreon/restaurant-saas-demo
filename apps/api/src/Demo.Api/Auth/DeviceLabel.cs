namespace Demo.Api.Auth;

/// <summary>
/// Names the browser and system a sign-in came from, such as "Chrome on Windows", from a fixed list, so the session
/// row never keeps the raw User-Agent.
/// </summary>
internal static class DeviceLabel
{
    public const string Unknown = "Unknown device";

    // Order matters: Edge, Opera and Samsung Internet also say Chrome; Chrome also says Safari.
    private static readonly (string Token, string Name)[] _browsers =
    [
        ("Edg", "Edge"),
        ("OPR/", "Opera"),
        ("SamsungBrowser/", "Samsung Internet"),
        ("Firefox/", "Firefox"),
        ("FxiOS/", "Firefox"),
        ("CriOS/", "Chrome"),
        ("Chrome/", "Chrome"),
        ("Safari/", "Safari"),
    ];

    // Order matters: iOS also says "like Mac OS X", Android and ChromeOS also say Linux.
    private static readonly (string Token, string Name)[] _systems =
    [
        ("iPhone", "iPhone"),
        ("iPad", "iPad"),
        ("Android", "Android"),
        ("CrOS", "ChromeOS"),
        ("Windows", "Windows"),
        ("Mac OS X", "macOS"),
        ("Linux", "Linux"),
    ];

    public static string FromUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return Unknown;
        }

        var browser = Find(_browsers, userAgent);
        var system = Find(_systems, userAgent);
        return (browser, system) switch
        {
            (null, null) => Unknown,
            (_, null) => browser,
            (null, _) => $"Browser on {system}",
            _ => $"{browser} on {system}",
        };
    }

    private static string? Find((string Token, string Name)[] candidates, string userAgent) =>
        candidates.FirstOrDefault(candidate => userAgent.Contains(candidate.Token, StringComparison.Ordinal)).Name;
}
