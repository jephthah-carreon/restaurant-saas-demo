using System.Net;
using Demo.Api.Security;

namespace Demo.IntegrationTests.Hosting;

/// <summary>
/// Sends writes the way the browser app does: same-origin fetch metadata, and the antiforgery token from the readable
/// cookie, fetched first from the host's token endpoint when the jar has none. A request marked <see cref="AsIs"/> goes out with only its own headers.
/// </summary>
internal sealed class BrowserAppHandler(CookieContainer cookies) : DelegatingHandler
{
    public static readonly HttpRequestOptionsKey<bool> AsIs = new("BrowserAppHandler.AsIs");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (IsRead(request.Method) || (request.Options.TryGetValue(AsIs, out var asIs) && asIs))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var uri = request.RequestUri!;
        if (ReadableToken(uri) is null)
        {
            using var fetch = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, TokenPath(uri)));
            using var fetched = await base.SendAsync(fetch, cancellationToken);
            fetched.EnsureSuccessStatusCode();
        }

        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Headers.Add(CsrfDefences.HeaderName, ReadableToken(uri));
        return await base.SendAsync(request, cancellationToken);
    }

    private static string TokenPath(Uri uri) =>
        uri.Host.StartsWith("admin.", StringComparison.Ordinal) ? "/api/platform/auth/csrf-token" : "/api/auth/csrf-token";

    private string? ReadableToken(Uri uri) => cookies.GetCookies(uri)[CsrfDefences.ReadableCookieName]?.Value;

    private static bool IsRead(HttpMethod method) => method == HttpMethod.Get || method == HttpMethod.Head || method == HttpMethod.Options;
}
