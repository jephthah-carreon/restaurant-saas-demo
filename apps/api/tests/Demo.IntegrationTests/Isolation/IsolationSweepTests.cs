using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.Data;
using Demo.Data.Identity;
using Demo.Data.Menus;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Ordering;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Devices;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Support;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Isolation;

/// <summary>
/// Isolation sweep (D6.1 (4)): every endpoint on a tenant host, called on tenant B's host with tenant A's IDs, answers as
/// if the ID didn't exist: 404 for an ID in the route, and for an ID in the body exactly what a made-up ID gets. Endpoints
/// are found at runtime, so a new one is swept, or fails here until it says how to be.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class IsolationSweepTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly string[] _tenantHostPrefixes = ["/api/backoffice", "/api/storefront", "/api/auth"];

    /// <summary>Route parameters that aren't IDs of a tenant's rows.</summary>
    private static readonly Dictionary<string, string> _notIds = new(StringComparer.Ordinal)
    {
        ["persona"] = "a fixed demo persona key, looked up inside the host's own tenant",
    };

    /// <summary>Endpoints with no ID in the route, and why none in the body names a tenant's row either.</summary>
    private static readonly Dictionary<string, string> _noTenantIds = new(StringComparer.Ordinal)
    {
        ["GET /api/storefront/stores/"] = "lists the host's tenant's stores",
        ["POST /api/storefront/orders/tracking"] = "finds an order by its private token; OrderTrackingTests tries another restaurant's",
        ["POST /api/storefront/tables/lookup"] = "finds a table by its signed token; TableOrderTests tries another restaurant's",
        ["GET /api/backoffice/me"] = "reads the signed-in member",
        ["GET /api/backoffice/settings/security/"] = "reads the host's tenant",
        ["GET /api/backoffice/settings/customer-details/"] = "reads the host's tenant",
        ["GET /api/backoffice/settings/customer-details/preview"] = "counts the host's tenant's orders",
        ["PUT /api/backoffice/settings/customer-details/"] = "writes the host's tenant",
        ["GET /api/backoffice/notices/"] = "reads the host's tenant",
        ["POST /api/backoffice/customers/search"] = "searches the host's tenant's customers; CustomerEndpointTests looks for another restaurant's",
        ["GET /api/backoffice/audit"] = "reads the host's tenant",
        ["GET /api/backoffice/devices/"] = "lists the host's tenant's devices in the member's stores",
        ["GET /api/backoffice/promo-codes/"] = "lists the host's tenant's codes",
        ["POST /api/backoffice/promo-codes/"] = "a code and what it takes off",
        ["GET /api/backoffice/menu/"] = "reads the host's tenant's menu",
        ["GET /api/backoffice/menu/preset-dishes"] = "a list in code, marked with the host's tenant's items",
        ["POST /api/backoffice/menu/categories/"] = "a name",
        ["POST /api/backoffice/menu/images"] = "a file",
        ["GET /api/backoffice/payments/"] = "lists the host's tenant's payment settings in the member's stores",
        ["GET /api/backoffice/reports/dashboard"] = "store ids in the query; ReportEndpointTests tries another restaurant's",
        ["GET /api/backoffice/reports/top-products"] = "store ids in the query; ReportEndpointTests tries another restaurant's",
        ["GET /api/backoffice/reports/sales-by-day"] = "store ids in the query; ReportEndpointTests tries another restaurant's",
        ["GET /api/backoffice/reports/products"] = "store ids in the query; ReportEndpointTests tries another restaurant's",
        ["GET /api/backoffice/reports/taxes"] = "store ids in the query; ReportEndpointTests tries another restaurant's",
        ["GET /api/backoffice/performance/"] = "describes the database",
        ["GET /api/backoffice/performance/comparison"] = "a report and years, of the host's tenant",
        ["POST /api/backoffice/performance/comparison"] = "a report and years, of the host's tenant",
        ["GET /api/backoffice/reports/refunds"] = "store ids in the query; ReportEndpointTests tries another restaurant's",
        ["PUT /api/backoffice/settings/security/"] = "writes the host's tenant",
        ["POST /api/auth/sign-in"] = "email and password",
        ["POST /api/auth/sign-in/second-factor"] = "a code for the pending sign-in in this browser",
        ["POST /api/auth/passkey/options"] = "no input",
        ["POST /api/auth/passkey/sign-in"] = "a WebAuthn assertion, checked against the host's tenant membership",
        ["POST /api/auth/sign-out"] = "the current session",
        ["POST /api/auth/visit"] = "a code sealed for one restaurant, refused before the endpoint on any other host",
        ["POST /api/auth/support"] = "a one-time code, looked up under the host's tenant",
        ["GET /api/auth/csrf-token"] = "no input",
        ["GET /api/auth/sessions/"] = "lists the signed-in member's sessions",
        ["POST /api/auth/sessions/sign-out-others"] = "the signed-in member's sessions",
        ["GET /api/auth/mfa/"] = "the signed-in account",
        ["POST /api/auth/mfa/authenticator/setup"] = "the signed-in account",
        ["POST /api/auth/mfa/authenticator/confirm"] = "a code for the signed-in account",
        ["POST /api/auth/mfa/recovery-codes"] = "the signed-in account",
        ["DELETE /api/auth/mfa/authenticator"] = "the signed-in account",
        ["POST /api/auth/demo/{persona}"] = "a fixed persona key, looked up inside the host's own tenant",
        ["POST /api/auth/mfa/passkeys/options"] = "the signed-in account",
        ["POST /api/auth/mfa/passkeys"] = "a WebAuthn attestation for the signed-in account",
        ["POST /api/auth/password-reset/"] = "an email address; the answer never says whether it exists",
        ["POST /api/auth/password-reset/confirm"] = "an account token, not a tenant's row",
    };

    /// <summary>Route parameter names too generic to fill by name alone: each route that uses one names its own ID.</summary>
    private static readonly HashSet<string> _genericNames = new(StringComparer.Ordinal) { "id" };

    /// <summary>Endpoints with a tenant's ID in the body, whatever their route has; swept by <see cref="Ids_in_a_body_get_the_answer_a_made_up_id_gets"/>.</summary>
    private static readonly HashSet<string> _bodyIdCases = new(StringComparer.Ordinal)
    {
        "POST /api/backoffice/staff/invites",
        "POST /api/backoffice/devices/",
        "POST /api/backoffice/menu/items/",
        "POST /api/backoffice/menu/items/from-preset",
        "POST /api/backoffice/menu/modifier-groups/",
        "PUT /api/backoffice/menu/items/{menuItemId:guid}",
        "PUT /api/backoffice/menu/modifier-groups/{modifierGroupId:guid}",
        "PUT /api/backoffice/menu/category-order",
        "POST /api/backoffice/stores/{storeId:guid}/orders/{orderId:guid}/refunds",
        "POST /api/backoffice/stores/{storeId:guid}/orders/{orderId:guid}/refunds/preview",
        "PUT /api/backoffice/menu/categories/{categoryId:guid}/item-order",
        "POST /api/storefront/{storeSlug}/quote/",
        "POST /api/storefront/{storeSlug}/orders/",
        "POST /api/auth/invites/lookup",
        "POST /api/auth/invites/accept",
    };

    /// <summary>What to send where an empty body is refused before the route is looked at.</summary>
    private static readonly Dictionary<string, object> _bodies = new(StringComparer.Ordinal)
    {
        ["PUT /api/backoffice/stores/{storeId:guid}/taxes/receipt"] = new { title = "Receipt" },
        ["POST /api/backoffice/stores/{storeId:guid}/orders/{orderId:guid}/discounts"] = new { percent = 10, reason = "Late" },
        ["POST /api/backoffice/stores/{storeId:guid}/orders/{orderId:guid}/refunds"] = new { kind = "full", reason = "late" },
        ["POST /api/backoffice/stores/{storeId:guid}/orders/{orderId:guid}/refunds/preview"] = new { kind = "full", reason = "late" },
        ["POST /api/storefront/{storeSlug}/orders/payment"] = new { token = "none" },
        ["POST /api/storefront/{storeSlug}/test-payments/"] = new { clientSecret = "none", approve = true },
        ["POST /api/storefront/{storeSlug}/orders/"] =
            new { cart = new { }, total = new { amount = 1, currency = "USD" }, contact = new { name = "A", email = "a@example.test", phone = "1" } },
    };

    private readonly string _hostA = $"sweep-a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"sweep-b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _ownerA = SignInRows.NewEmail("owner-a");
    private readonly string _ownerB = SignInRows.NewEmail("owner-b");
    private readonly string _storeMemberB = SignInRows.NewEmail("store-b");
    private Guid _tenantA;
    private Guid _tenantB;
    private Guid _ownerAId;
    private Guid _ownerBId;
    private readonly string _bothTenants = SignInRows.NewEmail("both");
    private Dictionary<string, string> _idsOfA = [];

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "sweep-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "sweep-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
        foreach (var (tenant, slug) in new[] { (_tenantA, "main-a"), (_tenantA, "second-a"), (_tenantB, "main-b"), (_tenantB, "second-b") })
        {
            await TenantRows.AddStoreAsync(sql, tenant, slug);
        }

        _ownerAId = await SignInRows.AddAccountAsync(sql, _ownerA, _password);
        await SignInRows.AddOwnerAsync(sql, _tenantA, _ownerAId);
        _ownerBId = await SignInRows.AddAccountAsync(sql, _ownerB, _password);
        await SignInRows.AddOwnerAsync(sql, _tenantB, _ownerBId);
        var storeMember = await SignInRows.AddMemberWithRoleAsync(
            sql, _tenantB, await SignInRows.AddAccountAsync(sql, _storeMemberB, _password), null,
            [.. PermissionCatalogue.All.Select(permission => permission.Key)]);
        await InviteRows.LimitToFirstStoreAsync(sql, _tenantB, storeMember);

        // A member of both tenants: their own tenant-A session must still be out of reach on B's host.
        var both = await SignInRows.AddAccountAsync(sql, _bothTenants, _password);
        await SignInRows.AddMemberWithRoleAsync(sql, _tenantA, both, null);
        await SignInRows.AddMemberWithRoleAsync(sql, _tenantB, both, null, [.. PermissionCatalogue.All.Select(permission => permission.Key)]);
        var menu = await AddMenuAsync(_tenantA);
        using var bothOnA = SignInRows.Browser(sql.Api, _hostA);
        var sessionOnA = await SignInRows.SignedInAsync(bothOnA, _bothTenants, _password);
        _idsOfA = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["storeSlug"] = "main-a",
            ["sessionId"] = sessionOnA.ToString(),
            ["/api/auth/mfa/passkeys/{id}|id"] = await AddPasskeyAsync(_ownerAId),
            ["/api/backoffice/notices/{id:guid}/read|id"] = await AddNoticeAsync(_tenantA),
            ["deviceId"] = await AddDeviceAsync(_tenantA, "main-a"),
            ["storeId"] = (await StoreIdAsync(_tenantA, "main-a")).ToString(),
            ["categoryId"] = menu.Category.ToString(),
            ["menuItemId"] = menu.Item.ToString(),
            ["modifierGroupId"] = menu.Group.ToString(),
            ["modifierOptionId"] = menu.Option.ToString(),
            ["taxComponentId"] = await AddTaxAsync(_tenantA, "main-a"),
            ["tableId"] = await AddTableAsync(_tenantA, "main-a"),
            ["promoCodeId"] = await AddPromoCodeAsync(_tenantA),
            ["orderId"] = await AddOrderAsync(_tenantA, "main-a"),
            ["customerId"] = await AddCustomerAsync(_tenantA),
        };
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public void Every_tenant_host_endpoint_is_swept_or_says_why_it_has_no_tenant_ids()
    {
        var endpoints = TenantHostEndpoints();
        var unswept = endpoints
            .Where(endpoint => IdParameters(endpoint).Count == 0)
            .Select(endpoint => endpoint.Key)
            .Where(key => !_noTenantIds.ContainsKey(key) && !_bodyIdCases.Contains(key))
            .ToList();
        var unknownIds = endpoints
            .SelectMany(endpoint => IdParameters(endpoint).Where(name => IdOfA(endpoint, name) is null).Select(name => $"{endpoint.Key}: {{{name}}}"))
            .ToList();
        var unsweptBodies = endpoints
            .Where(endpoint => endpoint.Endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType is { } body && HoldsIds(body))
            .Select(endpoint => endpoint.Key)
            .Except(_bodyIdCases)
            .ToList();
        var stale = _noTenantIds.Keys.Concat(_bodyIdCases).Except(endpoints.Select(endpoint => endpoint.Key)).ToList();

        unswept.ShouldBeEmpty("New tenant-host endpoints: add a body-ID case, or list them in _noTenantIds with the reason.");
        unsweptBodies.ShouldBeEmpty("Request bodies with IDs in them: add a body-ID case for each.");
        unknownIds.ShouldBeEmpty("Route IDs the sweep can't fill: add one of tenant A's IDs for each in InitializeAsync (generic names like {id} per route).");
        stale.ShouldBeEmpty("Listed endpoints that no longer exist.");
    }

    [Fact]
    public async Task Tenant_A_ids_in_the_route_are_404_for_tenant_B_owner_and_single_store_member()
    {
        var routeIdEndpoints = TenantHostEndpoints().Where(endpoint => IdParameters(endpoint).Count > 0).ToList();
        routeIdEndpoints.ShouldNotBeEmpty();
        var failures = new List<string>();

        foreach (var email in new[] { _ownerB, _storeMemberB, _bothTenants })
        {
            using var browser = await SignedInOnBAsync(email);
            foreach (var endpoint in routeIdEndpoints)
            {
                using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), FillRoute(endpoint));
                if (endpoint.Method is "POST" or "PUT" or "PATCH")
                {
                    request.Content = JsonContent.Create(_bodies.GetValueOrDefault(endpoint.Key, new { }));
                    request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                }

                using var response = await browser.SendAsync(request, Ct);
                var matched = response.Headers.TryGetValues(TestEndpointsStartupFilter.MatchedRouteHeader, out var routes) ? routes.Single() : null;
                if (email == _storeMemberB && endpoint.Endpoint.Metadata.GetMetadata<AllStoresRequired>() is not null)
                {
                    // Refused for the stores they work in, before the id is looked at.
                    if (await CodeAsync(response) != ErrorCatalogue.AllStoresRequired.Code)
                    {
                        failures.Add($"{email.Split('-')[0]} {endpoint.Key}: {(int)response.StatusCode} instead of all stores required");
                    }
                }
                else if (response.StatusCode != HttpStatusCode.NotFound || matched != endpoint.Endpoint.RoutePattern.RawText)
                {
                    failures.Add($"{email.Split('-')[0]} {endpoint.Key}: {(int)response.StatusCode} from {matched ?? "no endpoint"}");
                }
            }
        }

        failures.ShouldBeEmpty();
        (await PasskeyCountAsync(_ownerAId)).ShouldBe(1);
        (await SignInRows.SessionRowsAsync(sql)).ShouldContain(row => row.Id.ToString() == _idsOfA["sessionId"] && row.RevokedAtUtc == null);
    }

    [Fact]
    public async Task Tenant_B_own_ids_in_the_route_reach_the_endpoint_so_a_404_for_tenant_A_ids_means_isolation()
    {
        var routeIdEndpoints = TenantHostEndpoints().Where(endpoint => IdParameters(endpoint).Count > 0).ToList();
        using var otherSession = SignInRows.Browser(sql.Api, _hostB);
        var menu = await AddMenuAsync(_tenantB);
        var idsOfB = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["storeSlug"] = "main-b",
            ["sessionId"] = (await SignInRows.SignedInAsync(otherSession, _ownerB, _password)).ToString(),
            ["/api/auth/mfa/passkeys/{id}|id"] = await AddPasskeyAsync(_ownerBId),
            ["/api/backoffice/notices/{id:guid}/read|id"] = await AddNoticeAsync(_tenantB),
            ["deviceId"] = await AddDeviceAsync(_tenantB, "main-b"),
            ["storeId"] = (await StoreIdAsync(_tenantB, "main-b")).ToString(),
            ["categoryId"] = menu.Category.ToString(),
            ["menuItemId"] = menu.Item.ToString(),
            ["modifierGroupId"] = menu.Group.ToString(),
            ["modifierOptionId"] = menu.Option.ToString(),
            ["taxComponentId"] = await AddTaxAsync(_tenantB, "main-b"),
            ["tableId"] = await AddTableAsync(_tenantB, "main-b"),
            ["promoCodeId"] = await AddPromoCodeAsync(_tenantB),
            ["orderId"] = await AddOrderAsync(_tenantB, "main-b"),
            ["customerId"] = await AddCustomerAsync(_tenantB),
        };
        idsOfB.Keys.ShouldBe(_idsOfA.Keys, ignoreOrder: true, "Give tenant B an ID for every route ID tenant A has.");
        var failures = new List<string>();

        using var browser = await SignedInOnBAsync(_ownerB);
        foreach (var endpoint in routeIdEndpoints)
        {
            using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), FillRoute(endpoint, idsOfB));
            if (endpoint.Method is "POST" or "PUT" or "PATCH")
            {
                request.Content = JsonContent.Create(_bodies.GetValueOrDefault(endpoint.Key, new { }));
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            }

            using var response = await browser.SendAsync(request, Ct);
            var matched = response.Headers.TryGetValues(TestEndpointsStartupFilter.MatchedRouteHeader, out var routes) ? routes.Single() : null;
            if (response.StatusCode == HttpStatusCode.NotFound || matched != endpoint.Endpoint.RoutePattern.RawText)
            {
                failures.Add($"{endpoint.Key}: {(int)response.StatusCode} from {matched ?? "no endpoint"}");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task Ids_in_a_body_get_the_answer_a_made_up_id_gets()
    {
        var roleA = await InviteRows.RoleIdAsync(sql, _tenantA, SystemRoleKeys.Owner);
        var storeA = await StoreIdAsync(_tenantA, "main-a");
        var roleB = await InviteRows.AddRoleAsync(sql, _tenantB, Permissions.Orders.Read);
        var storeB = await StoreIdAsync(_tenantB, "main-b");
        using var ownerA = SignInRows.Browser(sql.Api, _hostA);
        await SignInRows.SignedInAsync(ownerA, _ownerA, _password);
        var invitedByA = SignInRows.NewEmail("invited-a");
        using var invited = await ownerA.PostAsJsonAsync(
            "/api/backoffice/staff/invites", new { email = invitedByA, displayName = "Invited", roleId = roleA, allStores = true }, Ct);
        invited.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tokenA = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, invitedByA)).Body);
        using var onItsOwnHost = await SignInRows.Browser(sql.Api, _hostA).PostAsJsonAsync("/api/auth/invites/lookup", new { token = tokenA }, Ct);
        onItsOwnHost.StatusCode.ShouldBe(HttpStatusCode.OK);
        var swept = new HashSet<string>(StringComparer.Ordinal);

        foreach (var email in new[] { _ownerB, _storeMemberB })
        {
            using var browser = await SignedInOnBAsync(email);
            using var control = await browser.PostAsJsonAsync("/api/backoffice/staff/invites",
                new { email = SignInRows.NewEmail("control"), displayName = "Control", roleId = roleB, storeIds = new[] { storeB } }, Ct);
            control.StatusCode.ShouldBe(HttpStatusCode.Created, email);

            await ShouldAnswerAlikeAsync(swept, browser, "/api/backoffice/staff/invites", HttpStatusCode.BadRequest, "request.rejected",
                new { email = SignInRows.NewEmail("x"), displayName = "X", roleId = roleA, allStores = true },
                new { email = SignInRows.NewEmail("x"), displayName = "X", roleId = Guid.NewGuid(), allStores = true });
            await ShouldAnswerAlikeAsync(swept, browser, "/api/backoffice/staff/invites", HttpStatusCode.BadRequest, "request.rejected",
                new { email = SignInRows.NewEmail("x"), displayName = "X", roleId = roleB, storeIds = new[] { storeA } },
                new { email = SignInRows.NewEmail("x"), displayName = "X", roleId = roleB, storeIds = new[] { Guid.NewGuid() } });

            using var device = await browser.PostAsJsonAsync("/api/backoffice/devices/", new { storeId = storeB, type = "pos", name = "Control" }, Ct);
            device.StatusCode.ShouldBe(HttpStatusCode.Created, email);
            await ShouldAnswerAlikeAsync(swept, browser, "/api/backoffice/devices/", HttpStatusCode.BadRequest, "request.invalid",
                new { storeId = storeA, type = "pos", name = "X" },
                new { storeId = Guid.NewGuid(), type = "pos", name = "X" });
        }

        await SweepMenuBodiesAsync(swept);
        await SweepQuoteAsync(swept);
        await SweepRefundAsync(swept);

        var emailsBefore = await InviteRows.QueuedEmailCountAsync(sql);
        using var anonymous = SignInRows.Browser(sql.Api, _hostB);
        var madeUp = Base64Url.EncodeToString(Guid.NewGuid().ToByteArray());
        await ShouldAnswerAlikeAsync(swept, anonymous, "/api/auth/invites/lookup", null, null, new { token = tokenA }, new { token = madeUp });
        await ShouldAnswerAlikeAsync(swept, anonymous, "/api/auth/invites/accept", null, null,
            new { token = tokenA, password = _password }, new { token = madeUp, password = _password });

        swept.ShouldBe(_bodyIdCases, ignoreOrder: true);
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(emailsBefore);
        (await InviteRows.AccountCountAsync(sql, invitedByA)).ShouldBe(0);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task ShouldAnswerAlikeAsync(
        HashSet<string> swept, HttpClient browser, string path, HttpStatusCode? status, string? code, object withIdOfA, object withMadeUpId,
        string method = "POST", string? ifMatch = null)
    {
        using var forA = await SendAsync(withIdOfA);
        using var madeUp = await SendAsync(withMadeUpId);

        forA.IsSuccessStatusCode.ShouldBeFalse(path);
        forA.StatusCode.ShouldBe(madeUp.StatusCode, path);
        (await CodeAsync(forA)).ShouldBe(await CodeAsync(madeUp), path);
        if (status is not null)
        {
            forA.StatusCode.ShouldBe(status.Value, path);
            (await CodeAsync(forA)).ShouldBe(code, path);
        }

        swept.Add($"{method} {forA.Headers.GetValues(TestEndpointsStartupFilter.MatchedRouteHeader).Single()}");

        async Task<HttpResponseMessage> SendAsync(object body)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(body) };
            if (ifMatch is not null)
            {
                request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            }

            return await browser.SendAsync(request, Ct);
        }
    }

    /// <summary>A line of tenant A's order in a refund of tenant B's.</summary>
    private async Task SweepRefundAsync(HashSet<string> swept)
    {
        var lineOfA = await LineOfAsync(_tenantA, await AddOrderAsync(_tenantA, "main-a", number: 2));
        var orderB = await AddOrderAsync(_tenantB, "main-b", number: 2);
        using var browser = await SignedInOnBAsync(_ownerB);
        var path = $"/api/backoffice/stores/{await StoreIdAsync(_tenantB, "main-b")}/orders/{orderB}";
        var etag = (await browser.GetFromJsonAsync<JsonElement>(path, Ct)).GetProperty("etag").GetString();
        object Of(Guid line) => new { kind = "lines", reason = "late", lines = new[] { new { lineId = line, quantity = 1 } } };

        foreach (var refunds in new[] { $"{path}/refunds", $"{path}/refunds/preview" })
        {
            await ShouldAnswerAlikeAsync(
                swept, browser, refunds, HttpStatusCode.BadRequest, "request.invalid", Of(lineOfA), Of(Guid.NewGuid()), ifMatch: etag);
        }
    }

    /// <summary>A quote, alone or in a refused order, names what it can't sell, so the whole answer is compared.</summary>
    private async Task SweepQuoteAsync(HashSet<string> swept)
    {
        var a = await AddMenuAsync(_tenantA);
        var b = await AddMenuAsync(_tenantB);
        using var visitor = SignInRows.Browser(sql.Api, _hostB);

        (await AnswerAsync(b.Item, Guid.NewGuid())).ShouldContain("choiceNotOffered");
        (await AnswerAsync(a.Item, b.Option)).ShouldBe(await AnswerAsync(Guid.NewGuid(), b.Option));
        (await AnswerAsync(a.Item, b.Option)).ShouldContain("notOnMenu");
        (await AnswerAsync(b.Item, a.Option)).ShouldBe(await AnswerAsync(b.Item, Guid.NewGuid()));

        (await RefusalAsync(b.Item, Guid.NewGuid())).ShouldContain("choiceNotOffered");
        (await RefusalAsync(a.Item, b.Option)).ShouldBe(await RefusalAsync(Guid.NewGuid(), b.Option));
        (await RefusalAsync(a.Item, b.Option)).ShouldContain("notOnMenu");
        (await RefusalAsync(b.Item, a.Option)).ShouldBe(await RefusalAsync(b.Item, Guid.NewGuid()));

        async Task<string> RefusalAsync(Guid item, Guid option)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/storefront/main-b/orders")
            {
                Content = JsonContent.Create(new
                {
                    cart = new { orderType = "pickup", lines = new[] { new { menuItemId = item, quantity = 1, optionIds = new[] { option } } } },
                    total = new { amount = 1, currency = "USD" },
                    contact = new { name = "A", email = "a@example.test", phone = "1" },
                }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await visitor.SendAsync(request, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            swept.Add($"POST {response.Headers.GetValues(TestEndpointsStartupFilter.MatchedRouteHeader).Single()}");
            return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("quote").GetRawText().Replace(item.ToString(), "item", StringComparison.Ordinal);
        }

        async Task<string> AnswerAsync(Guid item, Guid option)
        {
            var cart = new { orderType = "pickup", lines = new[] { new { menuItemId = item, quantity = 1, optionIds = new[] { option } } } };
            using var response = await visitor.PostAsJsonAsync("/api/storefront/main-b/quote", cart, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            swept.Add($"POST {response.Headers.GetValues(TestEndpointsStartupFilter.MatchedRouteHeader).Single()}");
            return (await response.Content.ReadAsStringAsync(Ct)).Replace(item.ToString(), "item", StringComparison.Ordinal);
        }
    }

    /// <summary>Tenant A's menu rows in tenant B's menu requests, each beside a control that B's own rows pass.</summary>
    private async Task SweepMenuBodiesAsync(HashSet<string> swept)
    {
        const string Menu = "/api/backoffice/menu";
        var a = await AddMenuAsync(_tenantA);
        var b = await AddMenuAsync(_tenantB);
        using var browser = await SignedInOnBAsync(_ownerB);
        object Item(Guid tax, Guid category, Guid group, Guid? image = null) => new
        {
            name = "X",
            basePrice = new { amount = 100, currency = "USD" },
            taxCategoryId = tax,
            dietaryTags = Array.Empty<string>(),
            categoryIds = new[] { category },
            modifierGroups = new[] { new { modifierGroupId = group } },
            imageId = image,
        };
        object Group(Guid tax, Guid? option) => new
        {
            name = "X",
            minSelections = 0,
            options = new[] { new { id = option, name = "X", priceDelta = new { amount = 0, currency = "USD" }, taxCategoryId = tax } },
        };
        using var control = await browser.PostAsJsonAsync($"{Menu}/items/", Item(b.Tax, b.Category, b.Group, b.Image), Ct);
        control.StatusCode.ShouldBe(HttpStatusCode.Created);

        var menu = await browser.GetFromJsonAsync<JsonElement>($"{Menu}/", Ct);
        string ETagOf(string rows, Guid id) =>
            menu.GetProperty(rows).EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id).GetProperty("etag").GetString()!;
        foreach (var (withA, madeUp) in new[]
        {
            (Item(a.Tax, b.Category, b.Group), Item(Guid.NewGuid(), b.Category, b.Group)),
            (Item(b.Tax, a.Category, b.Group), Item(b.Tax, Guid.NewGuid(), b.Group)),
            (Item(b.Tax, b.Category, a.Group), Item(b.Tax, b.Category, Guid.NewGuid())),
            (Item(b.Tax, b.Category, b.Group, a.Image), Item(b.Tax, b.Category, b.Group, Guid.NewGuid())),
        })
        {
            await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/items/", HttpStatusCode.BadRequest, "request.invalid", withA, madeUp);
            await ShouldAnswerAlikeAsync(
                swept, browser, $"{Menu}/items/{b.Item}", HttpStatusCode.BadRequest, "request.invalid", withA, madeUp, "PUT", ETagOf("items", b.Item));
        }

        object Preset(Guid category) => new { presetKey = "fish-tacos", basePrice = new { amount = 100, currency = "USD" }, categoryIds = new[] { category } };
        await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/items/from-preset", HttpStatusCode.BadRequest, "request.invalid", Preset(a.Category), Preset(Guid.NewGuid()));
        await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/modifier-groups/", HttpStatusCode.BadRequest, "request.invalid", Group(a.Tax, null), Group(Guid.NewGuid(), null));
        await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/modifier-groups/", HttpStatusCode.BadRequest, "request.invalid", Group(b.Tax, a.Option), Group(b.Tax, Guid.NewGuid()));
        foreach (var (withA, madeUp) in new[]
        {
            (Group(a.Tax, null), Group(Guid.NewGuid(), null)),
            (Group(b.Tax, a.Option), Group(b.Tax, Guid.NewGuid())),
        })
        {
            await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/modifier-groups/{b.Group}", HttpStatusCode.BadRequest, "request.invalid",
                withA, madeUp, "PUT", ETagOf("modifierGroups", b.Group));
        }

        await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/categories/{b.Category}/item-order", HttpStatusCode.Conflict, "request.conflict",
            new { itemIds = new[] { a.Item } }, new { itemIds = new[] { Guid.NewGuid() } }, "PUT",
            menu.GetProperty("categories").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == b.Category).GetProperty("itemOrderEtag").GetString());
        await ShouldAnswerAlikeAsync(swept, browser, $"{Menu}/category-order", HttpStatusCode.Conflict, "request.conflict",
            new { categoryIds = new[] { a.Category } }, new { categoryIds = new[] { Guid.NewGuid() } }, "PUT",
            menu.GetProperty("categoryOrderEtag").GetString());
    }

    /// <summary>Whether a request, or anything it holds, has an ID.</summary>
    private static bool HoldsIds(Type type)
    {
        if (type.IsArray || (type.IsGenericType && type != typeof(string)))
        {
            return (type.IsArray ? [type.GetElementType()!] : type.GetGenericArguments()).Any(HoldsIds);
        }

        return type == typeof(Guid)
            || (type.Assembly == typeof(AllStoresRequired).Assembly && !type.IsEnum && type.GetProperties().Any(property => HoldsIds(property.PropertyType)));
    }

    private async Task<HttpClient> SignedInOnBAsync(string email)
    {
        var browser = SignInRows.Browser(sql.Api, _hostB);
        (await SignInRows.SignedInAsync(browser, email, _password)).ShouldNotBe(Guid.Empty);
        using var me = await browser.GetAsync("/api/backoffice/me", Ct);
        me.StatusCode.ShouldBe(HttpStatusCode.OK, email);
        return browser;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        if (body.Length == 0)
        {
            return null;
        }

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private List<SweptEndpoint> TenantHostEndpoints() =>
    [
        .. sql.Api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Assembly != typeof(IsolationSweepTests).Assembly)
            .Where(endpoint => endpoint.RoutePattern.RawText is { } route
                && _tenantHostPrefixes.Any(prefix => route.StartsWith(prefix, StringComparison.Ordinal)))
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => new SweptEndpoint(method, endpoint))),
    ];

    private static List<string> IdParameters(SweptEndpoint endpoint) =>
        [.. endpoint.Endpoint.RoutePattern.Parameters.Select(parameter => parameter.Name).Where(name => !_notIds.ContainsKey(name))];

    private string? IdOfA(SweptEndpoint endpoint, string name) => IdIn(_idsOfA, endpoint, name);

    private static string? IdIn(Dictionary<string, string> ids, SweptEndpoint endpoint, string name) =>
        ids.TryGetValue($"{endpoint.Endpoint.RoutePattern.RawText}|{name}", out var routeId) ? routeId
        : !_genericNames.Contains(name) && ids.TryGetValue(name, out var id) ? id
        : null;

    private string FillRoute(SweptEndpoint endpoint, Dictionary<string, string>? ids = null)
    {
        ids ??= _idsOfA;
        var path = endpoint.Endpoint.RoutePattern.RawText!;
        foreach (var parameter in endpoint.Endpoint.RoutePattern.Parameters)
        {
            var value = _notIds.ContainsKey(parameter.Name) ? "owner" : Uri.EscapeDataString(IdIn(ids, endpoint, parameter.Name)!);
            path = Regex.Replace(path, $@"\{{\*{{0,2}}{Regex.Escape(parameter.Name)}(?=[:=?}}])[^}}]*\}}", value.Replace("$", "$$", StringComparison.Ordinal));
        }

        return path;
    }

    private async Task<string> AddNoticeAsync(Guid tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var notice = db.TenantNotices.Add(new TenantNotice
        {
            TenantId = tenantId,
            Kind = TenantNotice.SupportSessionEnded,
            SupportSessionId = Guid.NewGuid(),
            AdminName = "Avery",
            Reason = "Sweep",
            StartedAtUtc = DateTime.UtcNow.AddMinutes(-10),
            EndedAtUtc = DateTime.UtcNow,
            EndedBy = SupportSessionEnd.Manual,
            ChangesAllowed = false,
            CreatedAtUtc = DateTime.UtcNow,
        }).Entity;
        await db.SaveChangesAsync(Ct);
        return notice.Id.ToString();
    }

    private async Task<string> AddPasskeyAsync(Guid userId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<User>()
            .AddEntityFrameworkStores<DemoDbContext>()
            .AddUserStore<DemoUserStore>());
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var credentialId = Guid.NewGuid().ToByteArray();
        var added = await users.AddOrUpdatePasskeyAsync(
            (await users.FindByIdAsync(userId.ToString()))!,
            new UserPasskeyInfo(credentialId, [1, 2, 3], DateTimeOffset.UtcNow, 0, [], true, false, false, [1], [1]));
        added.Succeeded.ShouldBeTrue();
        return Base64Url.EncodeToString(credentialId);
    }

    private async Task<int> PasskeyCountAsync(Guid userId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM [identity].UserPasskey WHERE UserId = @user", connection);
        command.Parameters.AddWithValue("@user", userId);
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }

    private async Task<string> AddDeviceAsync(Guid tenantId, string storeSlug)
    {
        var storeId = await StoreIdAsync(tenantId, storeSlug);
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var device = db.Devices.Add(new Device { StoreId = storeId, Type = DeviceType.Pos, Name = "Sweep" }).Entity;
        await db.SaveChangesAsync(Ct);
        return device.Id.ToString();
    }

    private async Task<string> AddPromoCodeAsync(Guid tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var code = db.PromoCodes.Add(new() { Code = "SPRING", Percent = 10, Currency = "USD" }).Entity;
        await db.SaveChangesAsync(Ct);
        return code.Id.ToString();
    }

    private async Task<string> AddTableAsync(Guid tenantId, string storeSlug)
    {
        var storeId = await StoreIdAsync(tenantId, storeSlug);
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var table = db.StoreTables.Add(new StoreTable { StoreId = storeId, Name = "1" }).Entity;
        await db.SaveChangesAsync(Ct);
        return table.Id.ToString();
    }

    private async Task<string> AddTaxAsync(Guid tenantId, string storeSlug)
    {
        var storeId = await StoreIdAsync(tenantId, storeSlug);
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.TaxProfiles.Add(TaxPresets.Austin.ProfileFor(storeId));
        var tax = db.TaxComponents.Add(TaxPresets.Austin.ComponentsFor(storeId).Single()).Entity;
        await db.SaveChangesAsync(Ct);
        return tax.Id.ToString();
    }

    private async Task<Guid> LineOfAsync(Guid tenantId, string orderId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Set<OrderLine>()
            .Where(line => line.OrderId == Guid.Parse(orderId)).Select(line => line.Id).FirstAsync(Ct);
    }

    private async Task<string> AddOrderAsync(Guid tenantId, string storeSlug, int number = 1)
    {
        var storeId = await StoreIdAsync(tenantId, storeSlug);
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var order = db.Orders.Add(StaffOrderTests.PaidOrder(storeId, await StaffOrderTests.MenuAsync(db), number)).Entity;
        await db.SaveChangesAsync(Ct);
        return order.Id.ToString();
    }

    private async Task<string> AddCustomerAsync(Guid tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var customer = db.Customers.Add(new() { Name = "Sweep", FirstOrderAtUtc = DateTime.UtcNow, LastOrderAtUtc = DateTime.UtcNow }).Entity;
        await db.SaveChangesAsync(Ct);
        return customer.Id.ToString();
    }

    private async Task<(Guid Category, Guid Item, Guid Group, Guid Option, Guid Tax, Guid Image)> AddMenuAsync(Guid tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await db.ProvisionMenuAsync(Ct);
        var tax = await db.TaxCategories.Select(category => category.Id).FirstAsync(Ct);
        var category = db.Categories.Add(new Category { MenuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct), Name = "Sweep" }).Entity;
        var item = db.MenuItems.Add(new MenuItem { Name = "Sweep", BasePrice = 1m, TaxCategoryId = tax }).Entity;
        var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Sweep" }).Entity;
        var option = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = group.Id, Name = "Sweep" }).Entity;
        db.CategoryItems.Add(new CategoryItem { CategoryId = category.Id, MenuItemId = item.Id });
        var image = db.MenuImages.Add(new MenuImage { SmallWidth = 1, SmallHeight = 1, LargeWidth = 1, LargeHeight = 1, UnusedSinceUtc = null }).Entity;
        await db.SaveChangesAsync(Ct);
        return (category.Id, item.Id, group.Id, option.Id, tax, image.Id);
    }

    private async Task<Guid> StoreIdAsync(Guid tenantId, string slug)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("SELECT Id FROM app.Store WHERE TenantId = @tenant AND Slug = @slug", connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@slug", slug);
        return (Guid)(await command.ExecuteScalarAsync(Ct))!;
    }

    private sealed record SweptEndpoint(string Method, RouteEndpoint Endpoint)
    {
        public string Key => $"{Method} {Endpoint.RoutePattern.RawText}";
    }
}
