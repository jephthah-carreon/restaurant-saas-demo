using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Demo.Api.Realtime;
using Demo.Data;
using Demo.Data.Messaging;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Checkout;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Ordering;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Realtime;

/// <summary>Changes reach open pages, and only those that may see them (D11.1).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class HubTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Backoffice = "/hubs/backoffice";
    private const string Storefront = "/hubs/storefront";
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private readonly string _password = SignInRows.NewPassword();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private WebApplicationFactory<Program> _api = null!;
    private Restaurant _ours = null!;
    private Restaurant _theirs = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_clock)));
        _ours = await AddRestaurantAsync("live-ours");
        _theirs = await AddRestaurantAsync("live-theirs");
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    [Fact]
    public async Task Staff_hear_of_the_orders_of_the_store_they_watch_and_of_no_other()
    {
        await using var austin = await OwnerAsync(_ours);
        await using var boston = await OwnerAsync(_ours);
        await using var other = await OwnerAsync(_theirs);
        (await austin.WatchOrdersAsync(_ours.Austin)).ShouldBeTrue();
        (await boston.WatchOrdersAsync(_ours.Boston)).ShouldBeTrue();
        (await other.WatchOrdersAsync(_theirs.Austin)).ShouldBeTrue();

        var order = await AddPaidOrderAsync(_ours);
        await DeliverAsync();

        var heard = await austin.NextAsync();
        heard.EnumerateObject().Select(field => field.Name).ShouldBe(["storeId", "orderId", "number", "status", "etag"], "no customer details");
        (heard.GetProperty("storeId").GetGuid(), heard.GetProperty("orderId").GetGuid(), heard.GetProperty("number").GetInt32(), heard.GetProperty("status").GetString())
            .ShouldBe((_ours.Austin, order.Id, 1, "paid"));
        heard.GetProperty("etag").GetString().ShouldBe($"\"{Convert.ToBase64String(order.RowVersion)}\"");
        await boston.HeardNothingAsync();
        await other.HeardNothingAsync();
    }

    [Fact]
    public async Task Every_change_of_an_order_is_heard_until_the_store_is_no_longer_watched()
    {
        await using var staff = await OwnerAsync(_ours);
        await staff.WatchOrdersAsync(_ours.Austin);
        var order = await AddPaidOrderAsync(_ours);
        await DeliverAsync();
        (await staff.NextAsync()).GetProperty("status").GetString().ShouldBe("paid");

        await ChangeAsync(_ours, order.Id, row => row.MoveTo(OrderStatus.Preparing, _clock.GetUtcNow().UtcDateTime, ActorType.System, null));
        await DeliverAsync();
        (await staff.NextAsync()).GetProperty("status").GetString().ShouldBe("preparing");

        await staff.Connection.InvokeAsync("StopWatchingOrders", _ours.Austin, Ct);
        await ChangeAsync(_ours, order.Id, row => row.MoveTo(OrderStatus.Ready, _clock.GetUtcNow().UtcDateTime, ActorType.System, null));
        await DeliverAsync();
        await staff.HeardNothingAsync();
    }

    [Fact]
    public async Task Staff_cannot_watch_a_store_that_is_not_theirs()
    {
        await using var cook = await MemberAsync(_ours, _ours.Austin, Permissions.Orders.Read);
        await using var owner = await OwnerAsync(_ours);
        await using var designer = await MemberAsync(_ours, _ours.Austin, Permissions.Menus.Read);

        (await cook.WatchOrdersAsync(_ours.Austin)).ShouldBeTrue();
        (await cook.WatchOrdersAsync(_ours.Boston)).ShouldBeFalse();
        (await owner.WatchOrdersAsync(_theirs.Austin)).ShouldBeFalse();
        (await owner.WatchOrdersAsync(Guid.NewGuid())).ShouldBeFalse();
        (await designer.WatchOrdersAsync(_ours.Austin)).ShouldBeFalse();
    }

    [Fact]
    public async Task Only_signed_in_staff_of_the_restaurant_can_connect()
    {
        using var visitor = SignInRows.Browser(_api, _ours.Host);
        using var foreign = SignInRows.Browser(_api, _ours.Host);
        using var platform = new HttpRequestMessage(HttpMethod.Post, $"{Backoffice}/negotiate?negotiateVersion=1");
        foreign.DefaultRequestHeaders.Add(TestEndpointsStartupFilter.SignedInTenantHeader, _theirs.Tenant.ToString());

        using var refused = await visitor.PostAsync($"{Backoffice}/negotiate?negotiateVersion=1", null, Ct);
        foreign.DefaultRequestHeaders.Add("Origin", $"https://{_ours.Host}");
        using var unseen = await foreign.GetAsync(Backoffice, Ct);
        using var onAdmin = PlatformRows.Browser(_api);
        using var elsewhere = await onAdmin.SendAsync(platform, Ct);

        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unseen.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Signing_out_closes_that_browsers_connections_and_no_other()
    {
        await using var leaving = await OwnerAsync(_ours);
        await using var staying = await OwnerAsync(_ours);

        (await leaving.Browser.PostAsync("/api/auth/sign-out", null, Ct)).Dispose();

        await leaving.ClosedAsync();
        await staying.StillOpenAsync();
    }

    [Fact]
    public async Task Signing_out_everywhere_else_keeps_only_this_browsers_connection()
    {
        await using var here = await OwnerAsync(_ours);
        await using var there = await OwnerAsync(_ours);

        (await here.Browser.PostAsync("/api/auth/sessions/sign-out-others", null, Ct)).Dispose();

        await there.ClosedAsync();
        await here.StillOpenAsync();
    }

    [Fact]
    public async Task A_change_of_role_or_stores_closes_the_members_connections_at_once()
    {
        await using var cook = await MemberAsync(_ours, _ours.Austin, Permissions.Orders.Read);
        await using var owner = await OwnerAsync(_ours);
        var cache = _api.Services.GetRequiredService<Data.Access.IMemberAccessCache>();

        await cache.ForgetMemberAsync(_ours.Tenant, cook.UserId, Ct);

        await cook.ClosedAsync();
        await owner.StillOpenAsync();

        await cache.ForgetTenantAsync(_ours.Tenant, Ct);
        await owner.ClosedAsync();
    }

    [Fact]
    public async Task Access_lost_in_any_other_way_is_noticed_by_the_regular_check()
    {
        await using var moved = await MemberAsync(_ours, _ours.Austin, Permissions.Orders.Read);
        await using var revoked = await OwnerAsync(_ours);
        await using var owner = await OwnerAsync(_ours);
        await InTenantAsync(_ours.Tenant, async db =>
        {
            var link = await db.MembershipStores.AsTracking().SingleAsync(Ct);
            db.MembershipStores.Remove(link);
            db.MembershipStores.Add(new() { MembershipId = link.MembershipId, StoreId = _ours.Boston });
            await db.SaveChangesAsync(Ct);
            await db.UserSessions.Where(session => session.Id == revoked.SessionId)
                .ExecuteUpdateAsync(set => set.SetProperty(session => session.RevokedAtUtc, _clock.GetUtcNow().UtcDateTime), Ct);
            return 0;
        });
        await _api.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>()
            .RemoveByTagAsync(Data.Access.MemberAccessCache.TenantTag(_ours.Tenant), Ct);

        await CheckAsync();

        await moved.ClosedAsync();
        await revoked.ClosedAsync();
        await owner.StillOpenAsync();
    }

    [Fact]
    public async Task A_page_whose_access_changed_connects_again_by_itself()
    {
        await using var cook = await MemberAsync(_ours, _ours.Austin, Permissions.Orders.Read);
        await using var page = await ConnectAsync(_ours.Host, Backoffice, cook.Cookies, SignInRows.Browser(_api, _ours.Host, cook.Cookies), reconnects: true);
        var again = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Connection.Reconnected += _ =>
        {
            again.TrySetResult();
            return Task.CompletedTask;
        };
        await page.StillOpenAsync();

        await _api.Services.GetRequiredService<Data.Access.IMemberAccessCache>().ForgetMemberAsync(_ours.Tenant, cook.UserId, Ct);

        await again.Task.WaitAsync(_patience, Ct);
        (await page.WatchOrdersAsync(_ours.Austin)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_page_whose_access_changes_while_it_connects_is_not_shut_out()
    {
        await using var cook = await MemberAsync(_ours, _ours.Austin, Permissions.Orders.Read);
        await using var page = await ConnectAsync(_ours.Host, Backoffice, cook.Cookies, SignInRows.Browser(_api, _ours.Host, cook.Cookies), reconnects: true);

        await _api.Services.GetRequiredService<Data.Access.IMemberAccessCache>().ForgetMemberAsync(_ours.Tenant, cook.UserId, Ct);

        // It was let in with the new access, or closed and back again.
        await EventuallyAsync(async () =>
        {
            try
            {
                return await page.WatchOrdersAsync(_ours.Austin);
            }
            catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException or IOException)
            {
                return false;
            }
        });
    }

    [Fact]
    public async Task A_password_changed_at_another_restaurant_closes_the_accounts_connections()
    {
        await using var owner = await OwnerAsync(_ours);
        await using var other = await OwnerAsync(_theirs);
        await CheckAsync();
        await owner.StillOpenAsync();
        await InTenantAsync(_ours.Tenant, async db =>
        {
            (await db.Users.AsTracking().SingleAsync(user => user.Email == _ours.OwnerEmail, Ct)).SecurityStamp = Guid.NewGuid().ToString();
            return await db.SaveChangesAsync(Ct);
        });

        await CheckAsync();

        await owner.ClosedAsync();
        await other.StillOpenAsync();
    }

    [Fact]
    public async Task A_support_session_watches_and_is_cut_off_when_it_ends()
    {
        var email = SignInRows.NewEmail("staff");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        using var admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, _clock.GetUtcNow()));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _ours.Tenant, reason = "Ticket 2001" }, Ct);
        var session = (await started.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var code = new Uri((await handoff.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("url").GetString()!).Fragment["#code=".Length..];
        var cookies = new CookieContainer();
        var browser = SignInRows.Browser(_api, _ours.Host, cookies);
        (await browser.PostAsJsonAsync("/api/auth/support", new { code }, Ct)).EnsureSuccessStatusCode();
        await using var support = await ConnectAsync(_ours.Host, Backoffice, cookies, browser);

        (await support.WatchOrdersAsync(_ours.Austin)).ShouldBeTrue();
        await CheckAsync();
        await support.StillOpenAsync();

        await using var storefront = await ConnectAsync(_ours.Host, Storefront, cookies, SignInRows.Browser(_api, _ours.Host, cookies));
        _clock.Advance(LiveConnectionChecks.IdleEnd / 2);
        (await browser.GetAsync("/api/backoffice/me", Ct)).EnsureSuccessStatusCode();
        _clock.Advance(LiveConnectionChecks.IdleEnd / 2);
        await CheckAsync();
        await storefront.ClosedAsync();
        (await InTenantAsync(_ours.Tenant, db => db.AuditLog.CountAsync(row => row.Action == "support.write_refused", Ct))).ShouldBe(0);
        await support.StillOpenAsync();

        (await admin.PostAsync($"/api/platform/support-sessions/{session}/end", null, Ct)).EnsureSuccessStatusCode();
        await CheckAsync();
        await support.ClosedAsync();
    }

    [Fact]
    public async Task A_customer_hears_of_their_own_order_only()
    {
        const string Token = "a-tracking-token-only-this-customer-has";
        await using var customer = await VisitorAsync(_ours);
        await using var nosy = await VisitorAsync(_ours);
        await using var elsewhere = await VisitorAsync(_theirs);
        var order = await AddPaidOrderAsync(_ours, order =>
            (order.TrackingTokenHash, order.EmailTokenHash) = (AccountTokens.Hash(Token), AccountTokens.Hash("the-token-in-the-email")));
        await AddPaidOrderAsync(_ours, number: 2);
        await using var fromEmail = await VisitorAsync(_ours);
        (await fromEmail.Connection.InvokeAsync<bool>("WatchOrder", "the-token-in-the-email", Ct)).ShouldBeTrue();

        (await customer.Connection.InvokeAsync<bool>("WatchOrder", Token, Ct)).ShouldBeTrue();
        (await nosy.Connection.InvokeAsync<bool>("WatchOrder", order.Id.ToString(), Ct)).ShouldBeFalse();
        (await elsewhere.Connection.InvokeAsync<bool>("WatchOrder", Token, Ct)).ShouldBeFalse();
        await DeliverAsync();

        var heard = await customer.NextAsync();
        heard.EnumerateObject().Select(field => (field.Name, field.Value.GetString())).ShouldBe([("status", "paid")]);
        await customer.HeardNothingAsync();
        await nosy.HeardNothingAsync();
        await elsewhere.HeardNothingAsync();
    }

    [Theory]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Cancelled)]
    public async Task A_finished_order_is_not_watched(OrderStatus status)
    {
        const string Token = "a-tracking-token-only-this-customer-has";
        await using var customer = await VisitorAsync(_ours);
        var order = await AddPaidOrderAsync(_ours, order => order.TrackingTokenHash = AccountTokens.Hash(Token));
        (await customer.Connection.InvokeAsync<bool>("WatchOrder", Token, Ct)).ShouldBeTrue();
        await InTenantAsync(_ours.Tenant, async db =>
        {
            var row = await db.Orders.AsTracking().SingleAsync(row => row.Id == order.Id, Ct);
            db.Entry(row).Property(entry => entry.Status).CurrentValue = status;
            return await db.SaveChangesAsync(Ct);
        });

        await DeliverAsync();

        (await customer.NextAsync()).GetProperty("status").GetString().ShouldBe(JsonNamingPolicy.CamelCase.ConvertName(status.ToString()));
        await using var late = await VisitorAsync(_ours);
        (await late.Connection.InvokeAsync<bool>("WatchOrder", Token, Ct)).ShouldBeFalse();
        _clock.Advance(LiveConnectionChecks.IdleEnd);
        await CheckAsync();
        await customer.ClosedAsync();
    }

    [Fact]
    public async Task A_customer_watches_only_a_store_that_sells()
    {
        await using var customer = await VisitorAsync(_ours);

        (await customer.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct)).ShouldBeTrue();
        (await customer.Connection.InvokeAsync<bool>("WatchStore", "nowhere", Ct)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("the price of an item", true, false)]
    [InlineData("an item sold out here", false, false)]
    [InlineData("the price of an item here", false, false)]
    [InlineData("an opening time", false, true)]
    [InlineData("the ordering settings", false, false)]
    [InlineData("the delivery fee", false, false)]
    [InlineData("the name of the store", false, true)]
    public async Task A_change_of_what_a_store_sells_is_heard_there_and_where_else_it_counts(string what, bool everywhere, bool listed)
    {
        await DeliverAsync();
        await using var austin = await VisitorAsync(_ours);
        await using var boston = await VisitorAsync(_ours);
        await using var stores = await VisitorAsync(_ours);
        await using var theirs = await VisitorAsync(_theirs);
        (await austin.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct)).ShouldBeTrue();
        (await boston.Connection.InvokeAsync<bool>("WatchStore", "boston", Ct)).ShouldBeTrue();
        await stores.Connection.InvokeAsync("WatchStores", Ct);
        (await theirs.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct)).ShouldBeTrue();

        await InTenantAsync(_ours.Tenant, async db =>
        {
            var item = await db.MenuItems.AsTracking().FirstAsync(Ct);
            switch (what)
            {
                case "the price of an item":
                    item.BasePrice += 1;
                    break;
                case "an item sold out here":
                    db.StoreSoldOuts.Add(new() { StoreId = _ours.Austin, MenuItemId = item.Id });
                    break;
                case "the price of an item here":
                    (await db.StoreMenuItems.AsTracking().FirstAsync(row => row.StoreId == _ours.Austin, Ct)).Price = 12.34m;
                    break;
                case "an opening time":
                    db.StoreOpeningPeriods.Remove(await db.StoreOpeningPeriods.AsTracking().FirstAsync(row => row.StoreId == _ours.Austin, Ct));
                    break;
                case "the delivery fee":
                    (await db.StorePaymentSettings.AsTracking().SingleAsync(row => row.StoreId == _ours.Austin, Ct)).DeliveryFeeMinor += 100;
                    break;
                case "the ordering settings":
                    db.StoreOrderingSettings.Remove(await db.StoreOrderingSettings.AsTracking().SingleAsync(row => row.StoreId == _ours.Austin, Ct));
                    break;
                default:
                    (await db.Stores.AsTracking().SingleAsync(row => row.Id == _ours.Austin, Ct)).Name = "Austin, by the river";
                    break;
            }

            return await db.SaveChangesAsync(Ct);
        });
        await DeliverAsync();

        await austin.MenuChangedAsync();
        if (listed)
        {
            await stores.MenuChangedAsync();
        }

        if (everywhere)
        {
            await boston.MenuChangedAsync();
        }

        await austin.HeardNothingAsync();
        await boston.HeardNothingAsync();
        await stores.HeardNothingAsync();
        await theirs.HeardNothingAsync();
    }

    [Fact]
    public async Task A_page_hears_of_the_last_store_it_asked_for_only()
    {
        await DeliverAsync();
        await using var customer = await VisitorAsync(_ours);
        await customer.Connection.InvokeAsync("WatchStores", Ct);
        await customer.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct);
        await customer.Connection.InvokeAsync<bool>("WatchStore", "boston", Ct);

        await InTenantAsync(_ours.Tenant, async db =>
        {
            (await db.Stores.AsTracking().SingleAsync(row => row.Id == _ours.Austin, Ct)).Name = "Austin, by the river";
            return await db.SaveChangesAsync(Ct);
        });
        await DeliverAsync();

        await customer.HeardNothingAsync();
    }

    [Fact]
    public async Task A_customers_idle_connection_ends_but_not_while_an_order_is_watched()
    {
        const string Token = "a-tracking-token-only-this-customer-has";
        await AddPaidOrderAsync(_ours, order => order.TrackingTokenHash = AccountTokens.Hash(Token));
        await using var idle = await VisitorAsync(_ours);
        await using var active = await VisitorAsync(_ours);
        await using var waiting = await VisitorAsync(_ours);
        await waiting.Connection.InvokeAsync<bool>("WatchOrder", Token, Ct);

        _clock.Advance(TimeSpan.FromMinutes(14));
        await active.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct);
        await CheckAsync();
        await idle.StillOpenAsync();
        _clock.Advance(TimeSpan.FromMinutes(1));
        await CheckAsync();

        await idle.ClosedAsync();
        await active.StillOpenAsync();
        await waiting.StillOpenAsync();
    }

    [Fact]
    public async Task One_connection_can_only_ask_so_often()
    {
        await using var visitor = await VisitorAsync(_ours);
        for (var call = 0; call < 30; call++)
        {
            await visitor.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct);
        }

        await Should.ThrowAsync<Microsoft.AspNetCore.SignalR.HubException>(() => visitor.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct));
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await visitor.Connection.InvokeAsync<bool>("WatchStore", "austin", Ct)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(Backoffice)]
    [InlineData(Storefront)]
    public async Task Another_site_cannot_connect_with_a_visitors_cookies(string hub)
    {
        await using var owner = await OwnerAsync(_ours);
        using var post = new HttpRequestMessage(HttpMethod.Post, $"{hub}/negotiate?negotiateVersion=1");
        post.Options.Set(BrowserAppHandler.AsIs, true);
        post.Headers.Add("Sec-Fetch-Site", "same-origin");

        using var withoutToken = await owner.Browser.SendAsync(post, Ct);
        var sibling = await Should.ThrowAsync<InvalidOperationException>(() => OpenSocketAsync(_ours.Host, hub, owner.Cookies, $"https://{_theirs.Host}"));
        using var own = await OpenSocketAsync(_ours.Host, hub, owner.Cookies, $"https://{_ours.Host}");

        await ProblemResponse.ShouldBeAsync(withoutToken, HttpStatusCode.Forbidden, "csrf.token_invalid");
        sibling.Message.ShouldContain("403");
        own.State.ShouldBe(WebSocketState.Open);
    }

    [Fact]
    public async Task This_instance_can_only_hold_so_many_connections()
    {
        await using var limited = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("RateLimits:LiveConnections", "1"));
        var origin = $"https://{_ours.Host}";
        using var first = await OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited);
        (await HandshakeAsync(first)).ShouldBe("{}");
        var open = limited.Services.GetRequiredService<LiveConnections>();
        await EventuallyAsync(() => Task.FromResult(open.All.Count == 1));
        using var second = await OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited);

        // Both messages may arrive together.
        var answer = await HandshakeAsync(second);
        if (answer == "{}")
        {
            answer += await ReadAsync(second);
        }

        answer.ShouldStartWith("{}");
        answer.ShouldContain("\"type\":7");
        await first.CloseAsync(WebSocketCloseStatus.NormalClosure, null, Ct);
        await EventuallyAsync(() => Task.FromResult(open.All.Count == 0));
        using var third = await OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited);
        (await HandshakeAsync(third)).ShouldBe("{}");
        await EventuallyAsync(() => Task.FromResult(open.All.Count == 1));
    }

    [Fact]
    public async Task Customers_cannot_take_the_places_kept_for_staff()
    {
        await using var limited = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("RateLimits:LiveConnections", "5"));
        await using var owner = await OwnerAsync(_ours);
        var origin = $"https://{_ours.Host}";
        var customers = new List<WebSocket>();
        for (var opened = 0; opened < 5; opened++)
        {
            customers.Add(await OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited));
            (await HandshakeAsync(customers[^1])).ShouldStartWith("{}");
        }

        var open = limited.Services.GetRequiredService<LiveConnections>();
        await EventuallyAsync(() => Task.FromResult(open.All.Count == 4));
        using var staff = await OpenSocketAsync(_ours.Host, Backoffice, owner.Cookies, origin, limited);
        (await HandshakeAsync(staff)).ShouldBe("{}");

        await EventuallyAsync(() => Task.FromResult(open.All.Count == 5));
        open.All.ShouldContain(connection => connection.SessionId != null);
        customers.ForEach(customer => customer.Dispose());
    }

    [Fact]
    public async Task A_closed_page_gives_its_place_back_and_a_socket_is_closed_from_the_server()
    {
        await using var limited = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("RateLimits:LiveConnectionsPerIp", "1"));
        await using var owner = await OwnerAsync(_ours);
        var origin = $"https://{_ours.Host}";
        using var socket = await OpenSocketAsync(_ours.Host, Backoffice, owner.Cookies, origin, limited);
        (await HandshakeAsync(socket)).ShouldBe("{}");
        await Should.ThrowAsync<InvalidOperationException>(() => OpenSocketAsync(_ours.Host, Backoffice, owner.Cookies, origin, limited));

        await EventuallyAsync(() => Task.FromResult(limited.Services.GetRequiredService<LiveConnections>().All.Count == 1));
        await limited.Services.GetRequiredService<Data.Access.IMemberAccessCache>().ForgetTenantAsync(_ours.Tenant, Ct);

        (await ReadAsync(socket)).ShouldBe("{\"type\":7,\"allowReconnect\":true}");
        await EventuallyAsync(async () =>
        {
            try
            {
                using var next = await OpenSocketAsync(_ours.Host, Backoffice, owner.Cookies, origin, limited);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        });
    }

    [Fact]
    public async Task One_address_can_only_hold_so_many_connections()
    {
        await using var limited = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("RateLimits:LiveConnectionsPerIp", "2"));
        var origin = $"https://{_ours.Host}";
        using var first = await OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited);
        using var second = await OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited);

        (await Should.ThrowAsync<InvalidOperationException>(() => OpenSocketAsync(_ours.Host, Storefront, new(), origin, limited)))
            .Message.ShouldContain("429");
        using var visitor = SignInRows.Browser(limited, _ours.Host);
        using var refused = await visitor.PostAsync($"{Storefront}/negotiate?negotiateVersion=1", null, Ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(30), "nobody knows when a place comes free");
        using var staff = await visitor.PostAsync($"{Backoffice}/negotiate?negotiateVersion=1", null, Ct);
        staff.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "guests on the restaurant's network don't take the staff's places");
    }

    private async Task<Restaurant> AddRestaurantAsync(string slug)
    {
        var host = $"{slug}-{Guid.NewGuid():N}.demo.localhost";
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, slug);
        await TenantRows.AddHostAsync(sql, tenant, host);
        await TenantRows.ProvisionMenuAsync(sql, tenant);
        await InTenantAsync(tenant, OrderableStore.AddAsync);
        await InTenantAsync(tenant, db =>
        {
            var side = db.ModifierGroups.Add(new() { Name = "Side" }).Entity;
            db.ModifierOptions.Add(new() { ModifierGroupId = side.Id, Name = "Onion rings" });
            return db.SaveChangesAsync(Ct);
        });
        await TenantRows.AddStoreAsync(sql, tenant, "boston");
        var stores = await InTenantAsync(tenant, db => db.Stores.ToDictionaryAsync(store => store.Slug, store => store.Id, Ct));
        var email = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        return new(tenant, host, stores["austin"], stores["boston"], email);
    }

    private Task<Order> AddPaidOrderAsync(Restaurant restaurant, Action<Order>? change = null, int number = 1) => InTenantAsync(restaurant.Tenant, async db =>
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var order = StaffOrderTests.NewOrder(restaurant.Austin, await StaffOrderTests.MenuAsync(db), number, now);
        change?.Invoke(order);
        order.MarkPaid(now, ActorType.System);
        db.Orders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order;
    });

    private Task<int> ChangeAsync(Restaurant restaurant, Guid id, Action<Order> change) => InTenantAsync(restaurant.Tenant, async db =>
    {
        change(await db.Orders.AsTracking().SingleAsync(order => order.Id == id, Ct));
        return await db.SaveChangesAsync(Ct);
    });

    /// <summary>Hands the waiting messages to their handlers, as the dispatcher does when a save signals them.</summary>
    private async Task DeliverAsync()
    {
        _clock.SetUtcNow(DateTimeOffset.UtcNow > _clock.GetUtcNow() ? DateTimeOffset.UtcNow : _clock.GetUtcNow());
        await _api.Services.GetRequiredService<OutboxProcessor>().ProcessDueAsync(Ct);
        (await InTenantAsync(_ours.Tenant, db => db.OutboxMessages.Where(message => message.ProcessedAtUtc == null)
            .Select(message => message.LastError ?? "not due").ToListAsync(Ct))).ShouldBeEmpty();
    }

    private Task CheckAsync() => _api.Services.GetRequiredService<LiveConnectionChecks>().RunAsync(Ct);

    private async Task<Page> OwnerAsync(Restaurant restaurant) => await StaffAsync(restaurant, restaurant.OwnerEmail);

    private async Task<Page> MemberAsync(Restaurant restaurant, Guid storeId, params string[] permissions)
    {
        var email = SignInRows.NewEmail("cook");
        var user = await SignInRows.AddAccountAsync(sql, email, _password);
        var member = await SignInRows.AddMemberWithRoleAsync(sql, restaurant.Tenant, user, null, permissions);
        await InTenantAsync(restaurant.Tenant, async db =>
        {
            (await db.Memberships.AsTracking().SingleAsync(row => row.Id == member, Ct)).AllStores = false;
            db.MembershipStores.Add(new() { MembershipId = member, StoreId = storeId });
            return await db.SaveChangesAsync(Ct);
        });
        var page = await StaffAsync(restaurant, email);
        page.UserId = user;
        return page;
    }

    private async Task<Page> StaffAsync(Restaurant restaurant, string email)
    {
        var cookies = new CookieContainer();
        var browser = SignInRows.Browser(_api, restaurant.Host, cookies);
        var session = await SignInRows.SignedInAsync(browser, email, _password);
        var page = await ConnectAsync(restaurant.Host, Backoffice, cookies, browser);
        page.SessionId = session;
        return page;
    }

    private Task<Page> VisitorAsync(Restaurant restaurant)
    {
        var cookies = new CookieContainer();
        return ConnectAsync(restaurant.Host, Storefront, cookies, SignInRows.Browser(_api, restaurant.Host, cookies));
    }

    private async Task<Page> ConnectAsync(string host, string hub, CookieContainer cookies, HttpClient browser, bool reconnects = false)
    {
        var builder = new HubConnectionBuilder()
            .WithUrl($"https://{host}{hub}", options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.Headers["Origin"] = $"https://{host}";
                options.HttpMessageHandlerFactory = _ => new BrowserAppHandler(cookies)
                {
                    InnerHandler = new CookieContainerHandler(cookies) { InnerHandler = _api.Server.CreateHandler() },
                };
            });
        var connection = (reconnects ? builder.WithAutomaticReconnect([TimeSpan.Zero]) : builder).Build();
        var page = new Page(connection, browser, cookies);
        await connection.StartAsync(Ct);
        if (!reconnects)
        {
            // Started only means that the server answered; a call is answered once it knows the connection.
            await page.StillOpenAsync();
        }

        return page;
    }

    private Task<WebSocket> OpenSocketAsync(
        string host, string hub, CookieContainer cookies, string origin, WebApplicationFactory<Program>? api = null)
    {
        var client = (api ?? _api).Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers.Origin = origin;
            request.Headers.Cookie = cookies.GetCookieHeader(new($"https://{host}"));
        };
        return client.ConnectAsync(new($"wss://{host}{hub}"), Ct);
    }

    private static async Task EventuallyAsync(Func<Task<bool>> happened)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (!await happened())
        {
            started.Elapsed.ShouldBeLessThan(_patience);
            await Task.Delay(50, Ct);
        }
    }

    private static async Task<string> HandshakeAsync(WebSocket socket)
    {
        await socket.SendAsync("{\"protocol\":\"json\",\"version\":1}\u001e"u8.ToArray(), WebSocketMessageType.Text, true, Ct);
        return await ReadAsync(socket);
    }

    /// <summary>The next message, without the separator behind it.</summary>
    private static async Task<string> ReadAsync(WebSocket socket)
    {
        var buffer = new byte[4096];
        var read = await socket.ReceiveAsync(buffer, Ct).WaitAsync(_patience, Ct);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, read.Count).TrimEnd('\u001e');
    }

    private async Task<T> InTenantAsync<T>(Guid tenant, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private sealed record Restaurant(Guid Tenant, string Host, Guid Austin, Guid Boston, string OwnerEmail);

    /// <summary>An open page: its browser, its connection and what it heard.</summary>
    private sealed class Page : IAsyncDisposable
    {
        private readonly System.Threading.Channels.Channel<JsonElement> _heard = System.Threading.Channels.Channel.CreateUnbounded<JsonElement>();
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Page(HubConnection connection, HttpClient browser, CookieContainer cookies)
        {
            (Connection, Browser, Cookies) = (connection, browser, cookies);
            connection.On<JsonElement>("OrderChanged", message => _heard.Writer.TryWrite(message));
            connection.On("MenuChanged", () => _heard.Writer.TryWrite(default));
            connection.Closed += _ =>
            {
                _closed.TrySetResult();
                return Task.CompletedTask;
            };
        }

        public HubConnection Connection { get; }

        public HttpClient Browser { get; }

        public CookieContainer Cookies { get; }

        public Guid SessionId { get; set; }

        public Guid UserId { get; set; }

        /// <summary>It still gets an answer. A method that doesn't exist isn't counted as a call.</summary>
        public async Task StillOpenAsync() =>
            await Should.ThrowAsync<Microsoft.AspNetCore.SignalR.HubException>(() => Connection.InvokeAsync("NoSuchMethod", Ct));

        /// <summary>Nothing more came in. The answer to a call comes after everything sent before it.</summary>
        public async Task HeardNothingAsync()
        {
            await StillOpenAsync();
            _heard.Reader.TryRead(out var message).ShouldBeFalse(message.ToString());
        }

        public Task<bool> WatchOrdersAsync(Guid storeId) => Connection.InvokeAsync<bool>("WatchOrders", storeId, Ct);

        public async Task<JsonElement> NextAsync() => await _heard.Reader.ReadAsync(Ct).AsTask().WaitAsync(_patience, Ct);

        public async Task MenuChangedAsync() => (await NextAsync()).ValueKind.ShouldBe(JsonValueKind.Undefined);

        public Task ClosedAsync() => _closed.Task.WaitAsync(_patience, Ct);

        public async ValueTask DisposeAsync()
        {
            await Connection.DisposeAsync();
            Browser.Dispose();
        }
    }
}
