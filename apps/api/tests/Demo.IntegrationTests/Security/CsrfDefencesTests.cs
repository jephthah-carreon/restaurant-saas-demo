using System.Net;
using Demo.Api.Security;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;

namespace Demo.IntegrationTests.Security;

/// <summary>
/// A write must come from the host's own origin and carry the signed-in user's antiforgery token (D5.7). Every tenant
/// host is the same site, so a sibling subdomain is the attacker these tests play.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class CsrfDefencesTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _sibling = $"https://b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private string _email = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "csrf");
        await TenantRows.AddHostAsync(sql, tenant, _hostA);
        _email = SignInRows.NewEmail("csrf");
        await SignInRows.AddMemberAsync(sql, tenant, await SignInRows.AddAccountAsync(sql, _email, _password));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_write_from_a_sibling_subdomain_is_refused_and_changes_nothing()
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        await SignInRows.SignedInAsync(browser, _email, _password);
        var token = await TokenAsync(browser, cookies);

        using var response = await SendAsIsAsync(browser, HttpMethod.Post, "/api/auth/sign-out", fetchSite: "same-site", origin: _sibling, token: token);

        await ShouldBeRefusedAsync(response, ErrorCatalogue.CsrfOriginRefused.Code);
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.SessionRowsAsync(sql)).ShouldHaveSingleItem().RevokedAtUtc.ShouldBeNull();
    }

    [Theory]
    [InlineData("same-site")]
    [InlineData("cross-site")]
    [InlineData("none")]
    public async Task Fetch_metadata_other_than_same_origin_is_refused_even_with_a_valid_token(string fetchSite)
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var token = await TokenAsync(browser, cookies);

        using var response = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", fetchSite: fetchSite, token: token);

        await ShouldBeRefusedAsync(response, ErrorCatalogue.CsrfOriginRefused.Code);
    }

    [Theory]
    [InlineData("sibling")]
    [InlineData("http")]
    [InlineData("null")]
    public async Task Without_fetch_metadata_a_foreign_origin_is_refused(string kind)
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var token = await TokenAsync(browser, cookies);
        var origin = kind switch
        {
            "sibling" => _sibling,
            "http" => $"http://{_hostA}",
            _ => "null",
        };

        using var response = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", origin: origin, token: token);

        await ShouldBeRefusedAsync(response, ErrorCatalogue.CsrfOriginRefused.Code);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task A_write_with_neither_fetch_metadata_nor_origin_is_refused(string method)
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var token = await TokenAsync(browser, cookies);

        using var response = await SendAsIsAsync(browser, new HttpMethod(method), "/api/backoffice/probe", token: token);

        await ShouldBeRefusedAsync(response, ErrorCatalogue.CsrfOriginRefused.Code);
    }

    [Fact]
    public async Task Without_fetch_metadata_the_hosts_own_origin_passes_on_to_the_token_check()
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var token = await TokenAsync(browser, cookies);

        using var withToken = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", origin: $"https://{_hostA}", token: token);
        using var withoutToken = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", origin: $"https://{_hostA}");

        withToken.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldBeRefusedAsync(withoutToken, ErrorCatalogue.CsrfTokenInvalid.Code);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("tampered")]
    [InlineData("another browser's")]
    public async Task A_same_origin_write_without_this_browsers_token_is_refused(string kind)
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var otherCookies = new CookieContainer();
        using var other = SignInRows.Browser(sql.Api, _hostA, otherCookies);
        var token = await TokenAsync(browser, cookies);
        var sent = kind switch
        {
            "missing" => null,
            "tampered" => token[..^4] + (token.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA"),
            _ => await TokenAsync(other, otherCookies),
        };

        using var response = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", fetchSite: "same-origin", token: sent);

        await ShouldBeRefusedAsync(response, ErrorCatalogue.CsrfTokenInvalid.Code);
    }

    [Fact]
    public async Task A_token_refusal_clears_the_readable_cookie_so_the_app_fetches_a_new_one()
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        await TokenAsync(browser, cookies);

        using var response = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", fetchSite: "same-origin");

        await ShouldBeRefusedAsync(response, ErrorCatalogue.CsrfTokenInvalid.Code);
        ReadableToken(cookies, _hostA).ShouldBeNull();
    }

    [Fact]
    public async Task A_same_origin_write_with_the_token_succeeds()
    {
        using var browser = SignInRows.Browser(sql.Api, _hostA);
        await SignInRows.SignedInAsync(browser, _email, _password);

        using var response = await browser.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_in_clears_the_anonymous_token_which_no_longer_works_and_a_fresh_one_does()
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var anonymousToken = await TokenAsync(browser, cookies);

        await SignInRows.SignedInAsync(browser, _email, _password);
        var clearedBySignIn = ReadableToken(cookies, _hostA) is null;
        using var withOldToken = await SendAsIsAsync(browser, HttpMethod.Post, "/api/backoffice/probe", fetchSite: "same-origin", token: anonymousToken);
        using var withNewToken = await browser.PostAsync("/api/backoffice/probe", null, TestContext.Current.CancellationToken);

        clearedBySignIn.ShouldBeTrue();
        await ShouldBeRefusedAsync(withOldToken, ErrorCatalogue.CsrfTokenInvalid.Code);
        withNewToken.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Signing_out_clears_the_readable_token()
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        await SignInRows.SignedInAsync(browser, _email, _password);

        using var response = await browser.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        ReadableToken(cookies, _hostA).ShouldBeNull();
    }

    [Fact]
    public async Task Revoking_the_current_session_clears_the_readable_token()
    {
        var cookies = new CookieContainer();
        using var browser = SignInRows.Browser(sql.Api, _hostA, cookies);
        var session = await SignInRows.SignedInAsync(browser, _email, _password);
        await TokenAsync(browser, cookies);

        using var response = await browser.DeleteAsync($"/api/auth/sessions/{session}", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        ReadableToken(cookies, _hostA).ShouldBeNull();
    }

    [Fact]
    public async Task Reads_are_not_checked()
    {
        using var browser = SignInRows.Browser(sql.Api, _hostA);
        await SignInRows.SignedInAsync(browser, _email, _password);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/sessions");
        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Origin", _sibling);

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Webhooks_opt_out_and_every_other_group_is_checked_by_default()
    {
        using var client = sql.Api.CreateClient();

        using var webhook = await PostWithNoHeadersAsync(client, "demo.localhost", "/api/webhooks/probe");
        using var platform = await PostWithNoHeadersAsync(client, "admin.demo.localhost", "/api/platform/probe");
        using var storefront = await PostWithNoHeadersAsync(client, _hostA, "/api/storefront/main/probe");

        webhook.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldBeRefusedAsync(platform, ErrorCatalogue.CsrfOriginRefused.Code);
        await ShouldBeRefusedAsync(storefront, ErrorCatalogue.CsrfOriginRefused.Code);
    }

    [Fact]
    public async Task A_signed_out_write_to_a_signed_in_endpoint_is_still_401()
    {
        using var client = sql.Api.CreateClient();

        using var response = await PostWithNoHeadersAsync(client, _hostA, "/api/auth/sessions/sign-out-others");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_token_endpoint_sets_host_prefixed_cookies_and_only_the_token_cookie_is_hidden_from_scripts()
    {
        using var client = sql.Api.CreateClient(new() { BaseAddress = new Uri($"https://{_hostA}"), HandleCookies = false });

        using var response = await client.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cookies = response.Headers.GetValues("Set-Cookie").ToDictionary(cookie => cookie.Split('=')[0], cookie => cookie.ToLowerInvariant());
        cookies.Keys.ShouldBe(["__Host-Antiforgery", "__Host-XSRF-TOKEN"], ignoreOrder: true);
        foreach (var cookie in cookies.Values)
        {
            cookie.ShouldContain("; secure");
            cookie.ShouldContain("; samesite=strict");
            cookie.ShouldContain("; path=/");
            cookie.ShouldNotContain("domain=");
        }

        cookies[CsrfDefences.TokenCookieName].ShouldContain("; httponly");
        cookies[CsrfDefences.ReadableCookieName].ShouldNotContain("httponly");
    }

    private static async Task<string> TokenAsync(HttpClient browser, CookieContainer cookies)
    {
        using var response = await browser.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return ReadableToken(cookies, browser.BaseAddress!.Host).ShouldNotBeNull();
    }

    private static string? ReadableToken(CookieContainer cookies, string host) =>
        cookies.GetCookies(new Uri($"https://{host}"))[CsrfDefences.ReadableCookieName]?.Value;

    private static async Task<HttpResponseMessage> SendAsIsAsync(
        HttpClient browser, HttpMethod method, string path, string? fetchSite = null, string? origin = null, string? token = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Options.Set(BrowserAppHandler.AsIs, true);
        if (fetchSite is not null)
        {
            request.Headers.Add("Sec-Fetch-Site", fetchSite);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (token is not null)
        {
            request.Headers.Add(CsrfDefences.HeaderName, token);
        }

        return await browser.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<HttpResponseMessage> PostWithNoHeadersAsync(HttpClient client, string host, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{host}{path}");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("code").GetString().ShouldBe(code);
        problem.GetProperty("title").GetString().ShouldBe("Request refused");
        problem.TryGetProperty("traceId", out _).ShouldBeTrue();
    }
}
