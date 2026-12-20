using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Audit;

/// <summary>D5.3 (1), D9.5 (3): every business-row change is audited with its fields, in the same transaction.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class AuditLogTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"audit-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "audit");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_request_audits_the_signed_in_member_and_where_they_called_from()
    {
        var email = SignInRows.NewEmail("owner");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        var membershipId = await SignInRows.AddOwnerAsync(sql, _tenant, userId);
        using var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        browser.DefaultRequestHeaders.UserAgent.ParseAdd("AuditProbe/1.0");

        using var response = await browser.PutAsJsonAsync(
            "/api/backoffice/settings/security", new { requireStaffMfa = true }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entry = (await EntriesAsync()).Single(row => row.EntityType == nameof(TenantSettings));
        entry.Action.ShouldBe("tenantSettings.created");
        entry.TenantId.ShouldBe(_tenant);
        entry.ActorType.ShouldBe(ActorType.StaffMember);
        entry.ActorId.ShouldBe(membershipId);
        entry.ActorName.ShouldBe("Owner");
        entry.UserId.ShouldBe(userId);
        entry.UserAgent.ShouldBe("AuditProbe/1.0");
        entry.TraceId.ShouldNotBeNullOrWhiteSpace();
        entry.DemoSessionId.ShouldBeNull();
        Field(entry, "RequireStaffMfa").GetProperty("after").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task An_update_records_only_the_changed_fields_before_and_after()
    {
        var storeId = await AddStoreAsync("chicago");
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken);
            store.Name = "Chicago Loop";
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var entry = (await EntriesAsync()).Single(row => row.Action == "store.updated");
        entry.EntityKey.ShouldBe(storeId.ToString());
        entry.ActorType.ShouldBe(ActorType.System);
        var fields = JsonDocument.Parse(entry.Changes!).RootElement.EnumerateArray().ToList();
        fields.Select(field => field.GetProperty("field").GetString()).ShouldBe(["Name"]);
        fields[0].GetProperty("before").GetString().ShouldBe("chicago");
        fields[0].GetProperty("after").GetString().ShouldBe("Chicago Loop");
    }

    [Fact]
    public async Task A_new_row_records_its_fields_without_the_bookkeeping_columns()
    {
        var storeId = await AddStoreAsync("boston");

        var entry = (await EntriesAsync()).Single(row => row.Action == "store.created");
        entry.EntityKey.ShouldBe(storeId.ToString());
        var fields = JsonDocument.Parse(entry.Changes!).RootElement.EnumerateArray()
            .Select(field => field.GetProperty("field").GetString()).ToList();
        fields.ShouldContain("Slug");
        fields.ShouldNotContain("TenantId");
        fields.ShouldNotContain("CreatedAtUtc");
        fields.ShouldNotContain("UpdatedBy");
        fields.ShouldNotContain("RowVersion");
        fields.ShouldNotContain("Id");
    }

    [Fact]
    public async Task Personal_data_is_audited_as_changed_without_the_names()
    {
        var userId = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("staff"), _password);
        var membershipId = await SignInRows.AddMemberAsync(sql, _tenant, userId);
        await InTenantAsync(async db =>
        {
            var membership = await db.Memberships.SingleAsync(row => row.Id == membershipId, TestContext.Current.CancellationToken);
            membership.DisplayName = "Renamed Person";
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var entries = await EntriesAsync();
        var entry = entries.Single(row => row.Action == "membership.updated");
        entry.Changes!.ShouldNotContain("Renamed Person");
        entry.Changes!.ShouldNotContain("\"Member\"");
        Field(entry, "DisplayName").GetProperty("changed").GetBoolean().ShouldBeTrue();
        entries.Single(row => row.Action == "membership.created").Changes!.ShouldNotContain("\"Member\"");
    }

    [Fact]
    public async Task Archiving_and_deleting_are_named_and_a_deleted_row_keeps_its_before_values()
    {
        var storeId = await AddStoreAsync("denver");
        var erieId = await AddStoreAsync("erie");
        var roleId = await InTenantAsync(async db =>
        {
            var role = new Role { Name = "Shift lead" };
            db.Roles.Add(role);
            db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionKey = Permissions.Reports.Read });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            return role.Id;
        });

        await InTenantAsync(async db =>
        {
            (await db.Stores.SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken)).ArchivedAtUtc = DateTime.UtcNow;
            db.RolePermissions.Remove(await db.RolePermissions.SingleAsync(row => row.RoleId == roleId, TestContext.Current.CancellationToken));
            db.Stores.Remove(await db.Stores.SingleAsync(row => row.Id == erieId, TestContext.Current.CancellationToken));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var entries = await EntriesAsync();
        entries.ShouldContain(row => row.Action == "store.archived" && row.EntityKey == storeId.ToString());
        entries.Single(row => row.Action == "rolePermission.deleted").EntityKey.ShouldBe($"{roleId}/{Permissions.Reports.Read}");
        var deleted = entries.Single(row => row.Action == "store.deleted");
        Field(deleted, "Name").GetProperty("before").GetString().ShouldBe("erie");
        Field(deleted, "Name").GetProperty("after").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_save_without_an_audit_context_fails_and_saves_nothing()
    {
        await using var services = sql.CreateServices(
            TimeProvider.System, services => services.AddScoped<AuditContextHolder>(), login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.Stores.Add(new Store { Slug = "unaudited", Name = "Unaudited", TimeZone = "America/Chicago", TaxMarket = Market.US });

        await Should.ThrowAsync<AuditContextMissingException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));

        (await InTenantAsync(db => db.Stores.CountAsync(TestContext.Current.CancellationToken))).ShouldBe(0);
    }

    [Fact]
    public async Task A_change_whose_audit_entry_cannot_be_written_is_not_saved()
    {
        var storeId = await AddStoreAsync("austin");
        await using var services = sql.CreateServices(
            TimeProvider.System,
            services => services.AddScoped(_ =>
            {
                var holder = new AuditContextHolder();
                holder.Use(AuditContext.System(new string('x', 300)));
                return holder;
            }),
            login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.Stores.SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken)).Name = "Not saved";

        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));

        (await InTenantAsync(db => db.Stores.Where(row => row.Id == storeId).Select(row => row.Name)
            .SingleAsync(TestContext.Current.CancellationToken))).ShouldBe("austin");
    }

    [Fact]
    public async Task A_row_updated_without_being_loaded_is_still_audited()
    {
        var storeId = await AddStoreAsync("tulsa");
        await InTenantAsync(async db =>
        {
            var loaded = await db.Stores.AsNoTracking().SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken);
            loaded.Name = "Tulsa Downtown";
            db.Stores.Update(loaded);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var entries = await EntriesAsync();
        var entry = entries.Single(row => row.Action == "store.updated");
        Field(entry, "Name").GetProperty("after").GetString().ShouldBe("Tulsa Downtown");
        Field(entry, "Name").GetProperty("beforeUnknown").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Setting_a_field_to_the_value_it_has_writes_nothing()
    {
        var storeId = await AddStoreAsync("omaha");
        await InTenantAsync(async db =>
        {
            (await db.Stores.SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken)).Name = "omaha";
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        (await EntriesAsync()).ShouldNotContain(row => row.Action == "store.updated");
    }

    [Fact]
    public async Task Restoring_an_archived_row_is_named()
    {
        var storeId = await AddStoreAsync("reno");
        await SetArchivedAsync(storeId, DateTime.UtcNow);
        await SetArchivedAsync(storeId, null);

        (await EntriesAsync()).Select(row => row.Action).ShouldBe(["store.created", "store.archived", "store.restored"]);
    }

    [Fact]
    public async Task A_save_retried_after_a_failure_audits_the_row_once()
    {
        await AddStoreAsync("boise");
        await InTenantAsync(async db =>
        {
            var store = new Store { Slug = "boise", Name = "Second", TimeZone = "America/Boise", TaxMarket = Market.US };
            db.Stores.Add(store);
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
            store.Slug = "boise-two";
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        (await EntriesAsync()).Count(row => row.Action == "store.created").ShouldBe(2);
    }

    [Fact]
    public async Task Signing_in_writes_no_audit_entry()
    {
        var email = SignInRows.NewEmail("signin");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddOwnerAsync(sql, _tenant, userId);
        var before = (await EntriesAsync()).Count;
        using var browser = SignInRows.Browser(sql.Api, _host);

        await SignInRows.SignedInAsync(browser, email, _password);

        (await EntriesAsync()).Count.ShouldBe(before);
    }

    [Fact]
    public async Task A_member_is_audited_as_staff_and_a_caller_without_a_session_as_anonymous()
    {
        var email = SignInRows.NewEmail("visitor");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        var membershipId = await SignInRows.AddOwnerAsync(sql, _tenant, userId);
        using var home = SignInRows.Browser(sql.Api, _host);
        using var signIn = await SignInRows.SignInAsync(home, email, _password);
        using var stranger = SignInRows.Browser(sql.Api, _host);
        var cookie = SignInRows.SessionCookie(signIn);

        var member = await ProbeAsync(home, cookie);
        var nobody = await ProbeAsync(stranger, cookie: null);

        member.GetProperty("actorType").GetString().ShouldBe(nameof(ActorType.StaffMember));
        member.GetProperty("actorId").GetGuid().ShouldBe(membershipId);
        member.GetProperty("demoSessionId").ValueKind.ShouldBe(JsonValueKind.Null);
        nobody.GetProperty("actorType").GetString().ShouldBe(nameof(ActorType.Anonymous));
    }

    private static async Task<JsonElement> ProbeAsync(HttpClient browser, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/backoffice/test/audit-context");
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private Task SetArchivedAsync(Guid storeId, DateTime? archivedAtUtc) => InTenantAsync(async db =>
    {
        var store = await db.Stores.IgnoreQueryFilters([QueryFilters.Archived]).SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken);
        store.ArchivedAtUtc = archivedAtUtc;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    });

    private static JsonElement Field(AuditLogEntry entry, string name) =>
        JsonDocument.Parse(entry.Changes!).RootElement.EnumerateArray().Single(field => field.GetProperty("field").GetString() == name);

    private Task<List<AuditLogEntry>> EntriesAsync() => InTenantAsync(db => db.AuditLog
        .Where(row => row.TenantId == _tenant).OrderBy(row => row.OccurredAtUtc).ToListAsync(TestContext.Current.CancellationToken));

    private Task<Guid> AddStoreAsync(string slug) => InTenantAsync(async db =>
    {
        var store = new Store { Slug = slug, Name = slug, TimeZone = "America/Chicago", TaxMarket = Market.US };
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private async Task InTenantAsync(Func<DemoDbContext, Task> work) => await InTenantAsync<int>(async db =>
    {
        await work(db);
        return 0;
    });

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
