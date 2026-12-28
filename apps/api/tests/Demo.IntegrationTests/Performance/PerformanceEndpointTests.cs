using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Performance;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Seed;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Tenancy;
using Demo.Seed.Volume;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Performance;

/// <summary>Reading one report in three ways, in the restaurant that has a database of its own (D13.1).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PerformanceEndpointTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/performance";
    private const int Orders = 300;

    private SqlServerFixture _performance = null!;
    private WebApplicationFactory<Program> _api = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _performance = await sql.PerformanceAsync();
        await _performance.ResetAsync();
        await PerformanceRestaurant.FillAsync(_performance, Orders);
        await SalesRows.RefreshAsync(_performance, TimeProvider.System);
        await PerformanceRestaurant.RegisterAsync(sql, _performance);
        _api = PlacedTenants.Api(sql, _performance);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Theory]
    [InlineData("days", 1)]
    [InlineData("products", 3)]
    [InlineData("taxes", 1)]
    public async Task A_run_reads_the_report_in_three_ways_that_agree(string report, int years)
    {
        using var browser = await AnalystAsync();

        using var started = await StartAsync(browser, report, years);
        var (comparison, timing) = await EndAsync(browser, report, years);
        using var again = await StartAsync(browser, report, years);

        started.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        comparison.GetProperty("state").GetString().ShouldBe("done");
        comparison.GetProperty("step").GetInt32().ShouldBe(comparison.GetProperty("steps").GetInt32());
        comparison.GetProperty("measured").GetArrayLength().ShouldBe(3);
        var result = comparison.GetProperty("result");
        var ways = result.GetProperty("ways").EnumerateArray().ToList();
        ways.Select(way => way.GetProperty("way").GetString()).ShouldBe(["orders", "columnstore", "summaries"]);
        foreach (var way in ways)
        {
            var runs = way.GetProperty("runsMs").EnumerateArray().Select(run => run.GetDouble()).ToList();
            runs.Count.ShouldBe(3);
            way.GetProperty("medianMs").GetDouble().ShouldBe(runs.Order().ElementAt(1));
            way.GetProperty("pagesRead").GetInt64().ShouldBePositive();
            way.GetProperty("rowsRead").GetInt64().ShouldBePositive();
            way.GetProperty("rows").GetInt32().ShouldBe(ways[0].GetProperty("rows").GetInt32());
            way.GetProperty("rowsThatDiffer").GetInt32().ShouldBe(0);
        }

        ways[0].GetProperty("rows").GetInt32().ShouldBePositive();
        ways[0].GetProperty("rowsRead").GetInt64().ShouldBeGreaterThan(ways[2].GetProperty("rowsRead").GetInt64());
        var to = result.GetProperty("to").GetDateTime();
        result.GetProperty("from").GetDateTime().ShouldBe(to.AddYears(-years).AddDays(1));
        result.GetProperty("measuredAt").GetDateTimeOffset().ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(2));
        result.GetProperty("database").GetProperty("orders").GetInt64().ShouldBe(Orders);
        timing.ShouldNotBeNull().ShouldMatch(@"^orders;dur=[\d.]+, columnstore;dur=[\d.]+, summaries;dur=[\d.]+$");
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        comparison.GetProperty("keptUntil").GetDateTimeOffset().ShouldBe(DateTimeOffset.UtcNow.AddMinutes(30), TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task Rows_read_from_a_columnstore_index_count()
    {
        await using var services = _performance.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(BigDataBistro.TenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        // With so few orders SQL Server doesn't choose the index itself.
        var query = db.Database.SqlQuery<int>($"SELECT COUNT([TotalMinor]) AS [Value] FROM [app].[Order] WITH (INDEX([NCCI_Order]))");

        var counted = await db.CountRowsReadAsync(query, useColumnstore: true, Ct);

        counted.Rows.ShouldBe([$"{Orders}"]);
        // It can read more: rows that earlier tests deleted stay in the index for a while.
        counted.RowsRead.ShouldBeGreaterThanOrEqualTo(Orders);
        // The other way may not use it.
        await Should.ThrowAsync<SqlException>(() => db.CountRowsReadAsync(query, useColumnstore: false, Ct));
    }

    [Fact]
    public async Task A_cent_in_the_summaries_shows_as_a_row_that_differs()
    {
        await using (var connection = await _performance.OpenAsync(DbLogin.Jobs))
        await using (var command = new SqlCommand("UPDATE TOP (1) rpt.SalesDay SET GrossMinor += 1;", connection))
        {
            (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        using var browser = await AnalystAsync();
        using var started = await StartAsync(browser, "days", 3);
        var (comparison, _) = await EndAsync(browser, "days", 3);

        comparison.GetProperty("result").GetProperty("ways").EnumerateArray().Select(way => way.GetProperty("rowsThatDiffer").GetInt32()).ShouldBe([0, 0, 1]);
    }

    [Fact]
    public async Task It_names_the_server_the_orders_and_when_the_summaries_were_built()
    {
        using var browser = await AnalystAsync();

        var database = await browser.GetFromJsonAsync<JsonElement>(Path, Ct);
        var none = await browser.GetFromJsonAsync<JsonElement>($"{Path}/comparison?report=days&years=1", Ct);

        database.GetProperty("server").GetString().ShouldStartWith("SQL Server 20");
        database.GetProperty("edition").GetString().ShouldBe("Express Edition");
        database.GetProperty("orders").GetInt64().ShouldBe(Orders);
        database.GetProperty("summariesBuiltAt").GetDateTimeOffset().ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
        none.GetProperty("state").GetString().ShouldBe("none");
    }

    [Fact]
    public async Task Who_starts_another_too_soon_waits_but_nobody_else_does()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var api = _api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(time)));
        using var browser = await AnalystAsync(api);
        using var other = await AnalystAsync(api);
        using var first = await StartAsync(browser, "taxes", 1);
        await EndAsync(browser, "taxes", 1);
        time.Advance(TimeSpan.FromSeconds(3));

        using var soon = await StartAsync(browser, "taxes", 3);
        using var others = await StartAsync(other, "taxes", 3);

        soon.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        soon.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(7));
        // Every visitor has the same demo account.
        others.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await EndAsync(other, "taxes", 3);
    }

    [Theory]
    [InlineData("refunds", 1)]
    [InlineData("days", 2)]
    public async Task Only_those_reports_and_periods_can_be_compared(string report, int years)
    {
        using var browser = await AnalystAsync();

        using var start = await StartAsync(browser, report, years);
        using var read = await browser.GetAsync($"{Path}/comparison?report={report}&years={years}", Ct);

        start.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        read.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Everybody_together_reads_the_refunds_a_few_times_a_minute()
    {
        using var browser = await AnalystAsync();
        List<HttpStatusCode> answers = [];
        TimeSpan? wait = null;
        // Other days each time, so no answer is one that was kept.
        for (var day = 1; day <= 11; day++)
        {
            using var response = await browser.GetAsync($"/api/backoffice/reports/refunds?period=custom&from=2026-01-{day:00}&to=2026-02-01", Ct);
            answers.Add(response.StatusCode);
            wait = response.Headers.RetryAfter?.Delta;
        }

        using var other = await browser.GetAsync("/api/backoffice/reports/taxes?period=last7Days", Ct);

        answers.Take(10).ShouldAllBe(status => status == HttpStatusCode.OK);
        answers[10].ShouldBe(HttpStatusCode.TooManyRequests);
        wait.ShouldNotBeNull().ShouldBeInRange(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_owner_elsewhere_has_no_performance_page()
    {
        var host = $"plain-{Guid.NewGuid():N}.demo.localhost";
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "plain");
        await TenantRows.AddHostAsync(sql, tenant, host);
        var (email, password) = (SignInRows.NewEmail("owner"), SignInRows.NewPassword());
        await SignInRows.AddOwnerAsync(sql, tenant, await SignInRows.AddAccountAsync(sql, email, password));
        using var browser = SignInRows.Browser(_api, host);
        await SignInRows.SignedInAsync(browser, email, password);

        using var start = await StartAsync(browser, "days", 1);

        start.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static Task<HttpResponseMessage> StartAsync(HttpClient browser, string report, int years) =>
        browser.PostAsJsonAsync($"{Path}/comparison", new { report, years }, Ct);

    private static async Task<(JsonElement Comparison, string? Timing)> EndAsync(HttpClient browser, string report, int years)
    {
        for (var tries = 0; tries < 240; tries++)
        {
            using var response = await browser.GetAsync($"{Path}/comparison?report={report}&years={years}", Ct);
            var comparison = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            if (comparison.GetProperty("state").GetString() != "running")
            {
                return (comparison, response.Headers.TryGetValues("Server-Timing", out var timing) ? timing.Single() : null);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), Ct);
        }

        throw new TimeoutException("The comparison never ended.");
    }

    private Task<HttpClient> AnalystAsync() => AnalystAsync(_api);

    private static async Task<HttpClient> AnalystAsync(WebApplicationFactory<Program> api)
    {
        var browser = SignInRows.Browser(api, "big-data-bistro.demo.localhost");
        using var signedIn = await browser.PostAsync("/api/auth/demo/analyst", null, Ct);
        signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        return browser;
    }
}
