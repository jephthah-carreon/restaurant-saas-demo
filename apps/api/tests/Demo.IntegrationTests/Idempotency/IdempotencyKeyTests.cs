using System.Net;
using System.Net.Http.Json;
using System.Text;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Idempotency;

/// <summary>A request with an idempotency key does its work once (D15.1 (6)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class IdempotencyKeyTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"i-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _probe = Guid.NewGuid().ToString("N");
    private readonly Guid _key = Guid.NewGuid();
    private Guid _tenant;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "once");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        _visitor = SignInRows.Browser(sql.Api, _host);
    }

    public ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_same_request_gets_the_first_answer_again_and_does_no_work()
    {
        using var first = await SendAsync();
        using var again = await SendAsync();

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        first.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        again.StatusCode.ShouldBe(HttpStatusCode.Created);
        again.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await again.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));
        again.Content.Headers.ContentType.ShouldBe(first.Content.Headers.ContentType);
        again.Headers.Location.ShouldBe(first.Headers.Location);
        again.Headers.ETag.ShouldBe(first.Headers.ETag);
        again.Headers.CacheControl!.NoStore.ShouldBeTrue();
        OnceProbes.Runs(_probe).ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("order-1")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task A_request_without_a_usable_key_is_refused(string? key)
    {
        using var response = await SendAsync(key: key);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.BadRequest, "idempotency.key_required");
        OnceProbes.Runs(_probe).ShouldBe(0);
    }

    [Fact]
    public async Task The_same_key_with_another_body_or_address_is_refused()
    {
        using var first = await SendAsync();
        using var otherBody = await SendAsync(note: "changed");
        using var otherAddress = await SendAsync(probe: _probe + "x");

        await ProblemResponse.ShouldBeAsync(otherBody, HttpStatusCode.Conflict, "idempotency.key_reused");
        await ProblemResponse.ShouldBeAsync(otherAddress, HttpStatusCode.Conflict, "idempotency.key_reused");
        OnceProbes.Runs(_probe).ShouldBe(1);
        OnceProbes.Runs(_probe + "x").ShouldBe(0);
    }

    [Fact]
    public async Task Another_restaurant_can_use_the_same_key()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "once-other");
        await TenantRows.AddHostAsync(sql, other, "x" + _host);
        using var elsewhere = SignInRows.Browser(sql.Api, "x" + _host);

        using var here = await SendAsync();
        using var there = await SendAsync(browser: elsewhere);

        there.StatusCode.ShouldBe(HttpStatusCode.Created);
        there.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        OnceProbes.Runs(_probe).ShouldBe(2);
    }

    [Fact]
    public async Task One_persons_answer_is_never_given_to_another()
    {
        using var one = await StaffAsync("one");
        using var two = await StaffAsync("two", owner: false);

        using var first = await SendAsync(browser: one, area: "backoffice");
        using var second = await SendAsync(browser: two, area: "backoffice");

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        await ProblemResponse.ShouldBeAsync(second, HttpStatusCode.Conflict, "idempotency.key_reused");
    }

    [Fact]
    public async Task Requests_at_the_same_moment_do_the_work_once()
    {
        // Fetches the security token first, so the eight share it.
        using var warmUp = await SendAsync(key: null);
        var gate = OnceProbes.Hold(_probe);
        var requests = Enumerable.Range(0, 8).Select(_ => SendAsync()).ToList();
        var working = Task.WhenAll(requests);

        // Seven are turned away while the eighth is still at work.
        for (var tries = 0; requests.Count(request => request.IsCompleted) < 7 && tries < 200; tries++)
        {
            await Task.Delay(50, Ct);
        }

        requests.Count(request => request.IsCompleted).ShouldBe(7);
        gate.SetResult();
        var responses = await working;

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        foreach (var refused in responses.Where(response => response.StatusCode != HttpStatusCode.Created))
        {
            refused.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(1));
            await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, "idempotency.in_progress");
        }

        OnceProbes.Runs(_probe).ShouldBe(1);
        using var later = await SendAsync();
        later.StatusCode.ShouldBe(HttpStatusCode.Created);
        OnceProbes.Runs(_probe).ShouldBe(1);
    }

    [Fact]
    public async Task A_client_that_goes_away_still_gets_the_first_answer_when_it_asks_again()
    {
        using var warmUp = await SendAsync(key: null);
        var gate = OnceProbes.Hold(_probe);
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var first = SendAsync(cancellationToken: gone.Token);
        for (var tries = 0; OnceProbes.Runs(_probe) == 0 && tries < 200; tries++)
        {
            await Task.Delay(50, Ct);
        }

        await gone.CancelAsync();
        gate.SetResult();
        await Should.ThrowAsync<OperationCanceledException>(first);
        var again = await SendAsync();
        for (var tries = 0; again.StatusCode == HttpStatusCode.Conflict && tries < 100; tries++)
        {
            again.Dispose();
            await Task.Delay(50, Ct);
            again = await SendAsync();
        }

        using (again)
        {
            again.StatusCode.ShouldBe(HttpStatusCode.Created);
            (await again.Content.ReadFromJsonAsync<OnceAnswer>(Ct)).ShouldBe(new OnceAnswer(1, "first"));
        }

        OnceProbes.Runs(_probe).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_request_keeps_the_key_since_part_of_its_work_may_be_done()
    {
        using var failed = await SendAsync(status: 0);
        using var again = await SendAsync(status: 0);

        failed.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, "idempotency.in_progress");
        OnceProbes.Runs(_probe).ShouldBe(1);
    }

    [Fact]
    public async Task A_body_over_64_KB_is_refused_before_it_is_read()
    {
        using var response = await SendAsync(note: new string('x', 65 * 1024));

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.RequestEntityTooLarge, "request.rejected");
        OnceProbes.Runs(_probe).ShouldBe(0);
    }

    [Fact]
    public async Task An_answer_that_cant_be_read_any_more_never_does_the_work_again()
    {
        using var first = await SendAsync();
        await InTenantAsync(db => db.IdempotencyKeys.ExecuteUpdateAsync(set => set.SetProperty(key => key.Response, new byte[40]), Ct));
        using var again = await SendAsync();

        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, "request.conflict");
        OnceProbes.Runs(_probe).ShouldBe(1);
    }

    [Fact]
    public async Task A_refused_request_keeps_nothing_so_the_key_works_again()
    {
        using var refused = await SendAsync(status: 409);
        using var corrected = await SendAsync();

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        corrected.StatusCode.ShouldBe(HttpStatusCode.Created);
        OnceProbes.Runs(_probe).ShouldBe(2);
    }

    [Fact]
    public async Task After_a_day_the_key_counts_as_new()
    {
        using var first = await SendAsync();
        await AgeAsync(TimeSpan.FromHours(23.9));
        using var sameDay = await SendAsync();
        await AgeAsync(TimeSpan.FromHours(24));
        using var nextDay = await SendAsync(note: "changed");

        sameDay.Headers.Contains("Idempotent-Replayed").ShouldBeTrue();
        nextDay.StatusCode.ShouldBe(HttpStatusCode.Created);
        nextDay.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        OnceProbes.Runs(_probe).ShouldBe(2);
    }

    [Fact]
    public async Task A_request_that_died_holding_the_key_lets_the_next_one_work_after_two_minutes()
    {
        var gate = OnceProbes.Hold(_probe);
        var stuck = SendAsync();
        for (var tries = 0; OnceProbes.Runs(_probe) == 0 && tries < 200; tries++)
        {
            await Task.Delay(50, Ct);
        }

        await AgeAsync(TimeSpan.FromMinutes(2));
        var next = SendAsync();
        for (var tries = 0; OnceProbes.Runs(_probe) < 2 && tries < 200; tries++)
        {
            await Task.Delay(50, Ct);
        }

        OnceProbes.Runs(_probe).ShouldBe(2);
        gate.SetResult();
        using var late = await stuck;
        using var answered = await next;
        using var again = await SendAsync();

        // The one that took over is the one whose answer is kept.
        (await again.Content.ReadFromJsonAsync<OnceAnswer>(Ct))!.Run.ShouldBe(2);
    }

    [Fact]
    public async Task The_kept_answer_cant_be_read_from_the_database()
    {
        using var response = await SendAsync(note: "Casey Probe");

        var row = await InTenantAsync(db => db.IdempotencyKeys.AsNoTracking().SingleAsync(Ct));
        row.Response.ShouldNotBeNull();
        var kept = Encoding.UTF8.GetString(row.Response);
        kept.ShouldNotContain("/made/1");
        kept.ShouldNotContain(Convert.ToBase64String(await response.Content.ReadAsByteArrayAsync(Ct)));
    }

    private Task<HttpResponseMessage> SendAsync(
        string? note = "first", int status = 201, HttpClient? browser = null, string? probe = null, string area = "storefront",
        CancellationToken? cancellationToken = null) =>
        SendAsync(_key.ToString(), note, status, browser, probe, area, cancellationToken);

    private async Task<HttpResponseMessage> SendAsync(
        string? key, string? note = "first", int status = 201, HttpClient? browser = null, string? probe = null, string area = "storefront",
        CancellationToken? cancellationToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/{area}/test/once/{probe ?? _probe}")
        {
            Content = JsonContent.Create(new OnceRequest(note, status)),
        };
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return await (browser ?? _visitor).SendAsync(request, cancellationToken ?? Ct);
    }

    private async Task<HttpClient> StaffAsync(string name, bool owner = true)
    {
        var email = SignInRows.NewEmail(name);
        var password = SignInRows.NewPassword();
        var userId = await SignInRows.AddAccountAsync(sql, email, password);
        await (owner ? SignInRows.AddOwnerAsync(sql, _tenant, userId) : SignInRows.AddMemberAsync(sql, _tenant, userId));
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, password);
        return browser;
    }

    private Task<int> AgeAsync(TimeSpan age) => InTenantAsync(db => db.IdempotencyKeys.ExecuteUpdateAsync(
        set => set.SetProperty(key => key.CreatedAtUtc, DateTime.UtcNow - age), Ct));

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
