namespace Demo.Api.Health;

/// <summary>
/// <c>dotnet Demo.Api.dll --probe</c>: checks the running API's live endpoint and exits 0 or 1, for the Compose
/// healthcheck in an image that has no shell or curl.
/// </summary>
internal static class HealthProbe
{
    private const string Argument = "--probe";
    private const string DefaultPort = "8080";

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(3);

    public static bool IsRequested(string[] args) => args is [Argument];

    public static Uri LiveUrl(string? httpPorts)
    {
        var port = httpPorts?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? DefaultPort;
        return new Uri($"http://localhost:{port}/health/live");
    }

    public static async Task<int> RunAsync(Uri liveUrl, HttpMessageHandler? handler = null)
    {
        using var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = _timeout;
        try
        {
            using var response = await client.GetAsync(liveUrl);
            if (response.IsSuccessStatusCode)
            {
                return 0;
            }

            await Console.Error.WriteLineAsync($"{liveUrl} answered {(int)response.StatusCode}.");
            return 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            await Console.Error.WriteLineAsync($"{liveUrl} didn't answer: {exception.Message}");
            return 1;
        }
    }
}
