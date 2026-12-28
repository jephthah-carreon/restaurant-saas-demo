using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.RateLimiting;
using Demo.Data.Access;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Seed;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace Demo.IntegrationTests.RateLimiting;

/// <summary>
/// Rate limits (D21.2): a coarse per-IP limit on every request, and tighter per-IP limits on real and demo sign-in.
/// A refused request gets 429, <c>Retry-After</c> and the catalogued <c>request.rate_limited</c> problem.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RateLimitTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string ClientIp = "198.51.100.7";
    private const string OtherIp = "198.51.100.8";

    private readonly List<WebApplicationFactory<Program>> _apis = [];

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        await SeedRows.SeedAsync(sql);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var api in _apis)
        {
            await api.DisposeAsync();
        }
    }

    [Fact]
    public async Task Real_sign_in_past_its_limit_is_refused_with_retry_after_and_rate_limited()
    {
        var api = Api(("RateLimits:SignInPerIpPerMinute", "2"));
        using var browser = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await SignInRows.SignInAsync(browser, "nobody@example.test", "wrong");
        using var second = await SignInRows.SignInAsync(browser, "nobody@example.test", "wrong");
        using var third = await SignInRows.SignInAsync(browser, "nobody@example.test", "wrong");

        first.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldBeRateLimitedAsync(third, maxRetryAfterSeconds: 60);
    }

    [Fact]
    public async Task A_payment_providers_messages_have_their_own_limit()
    {
        var api = Api(("RateLimits:PerIpPerMinute", "1"), ("RateLimits:WebhooksPerIpPerMinute", "2"));
        using var provider = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);
        Task<HttpResponseMessage> SendAsync() => provider.PostAsJsonAsync("/api/webhooks/stripe/us", new { }, Ct);

        using var first = await SendAsync();
        using var second = await SendAsync();
        using var third = await SendAsync();
        using var page = await provider.GetAsync("/api/auth/me", Ct);

        first.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        second.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        await ShouldBeRateLimitedAsync(third, maxRetryAfterSeconds: 60);
        page.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Sign_in_limits_count_each_client_address_and_each_sign_in_step_separately()
    {
        var api = Api(("RateLimits:SignInPerIpPerMinute", "1"));
        using var client = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);
        using var other = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), OtherIp);

        using var used = await SignInRows.SignInAsync(client, "nobody@example.test", "wrong");
        using var otherAddress = await SignInRows.SignInAsync(other, "nobody@example.test", "wrong");
        using var secondFactor = await client.PostAsJsonAsync("/api/auth/sign-in/second-factor", new { code = "000000" }, Ct);
        using var refused = await SignInRows.SignInAsync(client, "nobody@example.test", "wrong");

        used.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        otherAddress.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        secondFactor.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData("/api/auth/sign-in/second-factor")]
    [InlineData("/api/auth/passkey/options")]
    [InlineData("/api/auth/passkey/sign-in")]
    [InlineData("/api/auth/invites/lookup")]
    [InlineData("/api/auth/invites/accept")]
    [InlineData("/api/auth/password-reset")]
    [InlineData("/api/auth/password-reset/confirm")]
    public async Task Every_tenant_sign_in_step_and_account_link_endpoint_is_limited(string path)
    {
        var api = Api(("RateLimits:SignInPerIpPerMinute", "1"));
        using var browser = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await browser.PostAsJsonAsync(path, new { }, Ct);
        using var second = await browser.PostAsJsonAsync(path, new { }, Ct);

        first.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 60);
    }

    [Theory]
    [InlineData("/api/platform/auth/sign-in")]
    [InlineData("/api/platform/auth/sign-in/second-factor")]
    public async Task Platform_sign_in_steps_are_limited_on_the_admin_host(string path)
    {
        var api = Api(("RateLimits:SignInPerIpPerMinute", "1"));
        using var browser = From(PlatformRows.Browser(api), ClientIp);

        using var first = await browser.PostAsJsonAsync(path, new { email = "nobody@example.test", password = "wrong" }, Ct);
        using var second = await browser.PostAsJsonAsync(path, new { email = "nobody@example.test", password = "wrong" }, Ct);

        first.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 60);
    }

    [Fact]
    public async Task Persona_sign_in_is_limited_per_minute()
    {
        var api = Api(("Demo:Enabled", "true"), ("RateLimits:DemoSignInPerIpPerMinute", "1"));
        using var browser = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await browser.PostAsync("/api/auth/demo/owner", null, Ct);
        using var second = await browser.PostAsync("/api/auth/demo/manager", null, Ct);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 60);
    }

    [Fact]
    public async Task Persona_sign_in_is_also_limited_per_hour()
    {
        var api = Api(("Demo:Enabled", "true"), ("RateLimits:DemoSignInPerIpPerMinute", "5"), ("RateLimits:DemoSignInPerIpPerHour", "2"));
        using var browser = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await browser.PostAsync("/api/auth/demo/owner", null, Ct);
        using var second = await browser.PostAsync("/api/auth/demo/owner", null, Ct);
        using var third = await browser.PostAsync("/api/auth/demo/owner", null, Ct);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRateLimitedAsync(third, maxRetryAfterSeconds: 3600, minRetryAfterSeconds: 61);
    }

    [Fact]
    public async Task Platform_demo_sign_in_is_limited_per_hour()
    {
        var api = Api(("Demo:Enabled", "true"), ("RateLimits:DemoAdminPerIpPerHour", "1"));
        using var browser = From(PlatformRows.Browser(api), ClientIp);
        using var other = From(PlatformRows.Browser(api), OtherIp);

        using var first = await browser.PostAsync("/api/platform/auth/demo", null, Ct);
        using var second = await browser.PostAsync("/api/platform/auth/demo", null, Ct);
        using var otherAddress = await other.PostAsync("/api/platform/auth/demo", null, Ct);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        otherAddress.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 3600, minRetryAfterSeconds: 61);
    }

    [Fact]
    public async Task Every_request_counts_toward_the_coarse_per_address_limit_but_health_probes_do_not()
    {
        var api = Api(("RateLimits:PerIpPerMinute", "2"));
        using var browser = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);
        using var other = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), OtherIp);

        using var first = await browser.GetAsync("/api/auth/csrf-token", Ct);
        using var second = await browser.GetAsync("/api/auth/csrf-token", Ct);
        using var third = await browser.GetAsync("/api/auth/csrf-token", Ct);
        using var otherAddress = await other.GetAsync("/api/auth/csrf-token", Ct);
        using var live = await browser.GetAsync("/health/live", Ct);

        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        otherAddress.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRateLimitedAsync(third, maxRetryAfterSeconds: 60);
    }

    [Fact]
    public async Task Behind_the_proxy_each_forwarded_client_address_has_its_own_bucket()
    {
        var api = Api(("RateLimits:SignInPerIpPerMinute", "1"));
        using var proxied = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), "10.89.0.5");

        using var first = await SignInFromAsync(proxied, "203.0.113.7");
        using var otherClient = await SignInFromAsync(proxied, "203.0.113.8");
        using var refused = await SignInFromAsync(proxied, "203.0.113.7");

        first.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        otherClient.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldBeRateLimitedAsync(refused, maxRetryAfterSeconds: 60);
    }

    [Fact]
    public async Task Uploads_past_their_limit_are_refused_before_the_file_is_read()
    {
        var api = Api(("RateLimits:UploadsPerIpPerMinute", "1"));
        using var client = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await client.PostAsync("/api/backoffice/menu/images", null, Ct);
        using var second = await client.PostAsync("/api/backoffice/menu/images", null, Ct);

        first.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 60);
    }

    [Fact]
    public async Task Quotes_past_their_limit_are_refused()
    {
        var api = Api(("RateLimits:QuotesPerIpPerMinute", "1"));
        using var client = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await client.PostAsJsonAsync("/api/storefront/nowhere/quote", new { }, Ct);
        using var second = await client.PostAsJsonAsync("/api/storefront/nowhere/quote", new { }, Ct);

        first.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 60);
    }

    [Theory]
    [InlineData("RateLimits:CheckoutPerIpPerMinute", 60)]
    [InlineData("RateLimits:CheckoutPerIpPerHour", 3600)]
    public async Task Orders_past_their_limit_are_refused(string setting, int maxRetryAfterSeconds)
    {
        var api = Api((setting, "1"));
        using var client = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);

        using var first = await client.PostAsJsonAsync("/api/storefront/nowhere/orders", new { }, Ct);
        using var second = await client.PostAsJsonAsync("/api/storefront/nowhere/orders", new { }, Ct);

        first.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds);
    }

    [Fact]
    public async Task Refunds_and_their_previews_share_a_limit()
    {
        var api = Api(("RateLimits:RefundsPerIpPerMinute", "1"));
        using var client = From(SignInRows.Browser(api, SeedRows.HarborGrillHost), ClientIp);
        var refunds = $"/api/backoffice/stores/{Guid.NewGuid()}/orders/{Guid.NewGuid()}/refunds";

        using var first = await client.PostAsJsonAsync($"{refunds}/preview", new { }, Ct);
        using var second = await client.PostAsJsonAsync(refunds, new { }, Ct);

        first.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        await ShouldBeRateLimitedAsync(second, maxRetryAfterSeconds: 60);
    }

    [Theory]
    [InlineData("PerIpPerMinute")]
    [InlineData("SignInPerIpPerMinute")]
    [InlineData("DemoSignInPerIpPerMinute")]
    [InlineData("DemoSignInPerIpPerHour")]
    [InlineData("DemoAdminPerIpPerHour")]
    [InlineData("UploadsPerIpPerMinute")]
    [InlineData("QuotesPerIpPerMinute")]
    [InlineData("CheckoutPerIpPerMinute")]
    [InlineData("CheckoutPerIpPerHour")]
    [InlineData("RefundsPerIpPerMinute")]
    [InlineData("LiveConnectionsPerIp")]
    [InlineData("LiveConnections")]
    public void A_limit_below_one_stops_the_api_from_starting(string setting)
    {
        var api = Api(($"RateLimits:{setting}", "0"));

        Should.Throw<OptionsValidationException>(() => api.CreateClient()).Message.ShouldContain(setting);
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("203.0.113.7", "::ffff:203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    public void Addresses_that_one_connection_can_use_share_a_limit(string first, string second, bool shared)
    {
        static string Client(string ip) =>
            RateLimits.ClientAddress(new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse(ip) } });

        (Client(first) == Client(second)).ShouldBe(shared);
    }

    [Fact]
    public void Guessing_and_demo_accounts_are_limited_without_any_settings()
    {
        var shipped = new RateLimitOptions();

        (shipped.SignInPerIpPerMinute, shipped.DemoSignInPerIpPerMinute, shipped.DemoSignInPerIpPerHour, shipped.DemoAdminPerIpPerHour, shipped.VisitorRestaurantsPerIpPerDay)
            .ShouldBe((10, 10, 30, 3, 1));
        MemberAccessCache.Lifetime.ShouldBe(TimeSpan.FromSeconds(30));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> SignInFromAsync(HttpClient proxied, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new { email = "nobody@example.test", password = "wrong" }),
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await proxied.SendAsync(request, Ct);
    }

    private static HttpClient From(HttpClient client, string ip)
    {
        client.DefaultRequestHeaders.Add(TestEndpointsStartupFilter.RemoteIpHeader, ip);
        return client;
    }

    private static async Task ShouldBeRateLimitedAsync(HttpResponseMessage response, int maxRetryAfterSeconds, int minRetryAfterSeconds = 1)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var retryAfter = response.Headers.RetryAfter?.Delta?.TotalSeconds;
        retryAfter.ShouldNotBeNull();
        retryAfter.Value.ShouldBeInRange(minRetryAfterSeconds, maxRetryAfterSeconds);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().ShouldBe(ErrorCatalogue.RateLimited.Code);
        problem.GetProperty("status").GetInt32().ShouldBe(429);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
    }

    private WebApplicationFactory<Program> Api(params (string Key, string Value)[] settings)
    {
        var api = sql.Api.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });
        _apis.Add(api);
        return api;
    }
}
