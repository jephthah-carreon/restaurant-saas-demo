using Demo.Data;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>
/// The EF Core layer of tenant isolation: query filters, stamping and refused writes. These run as the jobs login, which
/// row-level security lets through, so the EF layer is the only thing between tenants here.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantIsolationTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateTime _archivedAt = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private ServiceProvider _services = null!;
    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "isolation-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "isolation-b");
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    [Fact]
    public async Task Each_tenant_sees_only_its_own_stores()
    {
        await AddStoreAsync(_tenantA, "a-main");
        await AddStoreAsync(_tenantB, "b-main");

        (await SlugsAsync(_tenantA, stores => stores)).ShouldBe(["a-main"]);
        (await SlugsAsync(_tenantB, stores => stores)).ShouldBe(["b-main"]);
    }

    [Fact]
    public async Task One_model_and_one_cached_query_serve_each_scope_its_own_tenant()
    {
        await AddStoreAsync(_tenantA, "a-main");
        await AddStoreAsync(_tenantB, "b-main");
        var models = new HashSet<object>(ReferenceEqualityComparer.Instance);

        foreach (var (tenant, expected) in new[] { (_tenantA, "a-main"), (_tenantB, "b-main"), (_tenantA, "a-main"), (_tenantB, "b-main") })
        {
            var slugs = await InTenantAsync(tenant, async db =>
            {
                models.Add(db.Model);
                return await db.Stores.Select(store => store.Slug).ToListAsync(TestContext.Current.CancellationToken);
            });

            slugs.ShouldBe([expected]);
        }

        models.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_query_with_no_tenant_set_throws()
    {
        await AddStoreAsync(_tenantA, "a-main");

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() =>
            InTenantAsync(null, db => db.Stores.ToListAsync(TestContext.Current.CancellationToken)));

        thrown.Message.ShouldBe("No tenant is set for this scope; platform code must call IgnoreTenantFilter().");
    }

    [Fact]
    public async Task A_new_store_gets_the_scope_tenant()
    {
        var storeId = await AddStoreAsync(_tenantA, "a-main");

        (await AllStoresAsync()).Single(store => store.Id == storeId).TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public async Task A_new_store_that_names_the_scope_tenant_is_saved()
    {
        await InTenantAsync(_tenantA, db =>
        {
            db.Stores.Add(NewStore("a-named", _tenantA));
            return db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        (await AllStoresAsync()).Single().TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public async Task A_new_store_for_another_tenant_is_refused()
    {
        await ShouldBeRefusedAsync<CrossTenantWriteException>(_tenantA, db =>
        {
            db.Stores.Add(NewStore("b-forged", _tenantB));
            return Task.CompletedTask;
        });

        (await AllStoresAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_new_store_with_no_tenant_set_is_refused()
    {
        await ShouldBeRefusedAsync<CrossTenantWriteException>(null, db =>
        {
            db.Stores.Add(NewStore("orphan"));
            return Task.CompletedTask;
        });

        (await AllStoresAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Changing_another_tenants_store_is_refused(bool saveAsync)
    {
        var storeId = await AddStoreAsync(_tenantB, "b-main");

        await ShouldBeRefusedAsync<CrossTenantWriteException>(_tenantA, async db =>
        {
            var store = await db.Stores.IgnoreTenantFilter().SingleAsync(TestContext.Current.CancellationToken);
            store.Name = "Taken over";
        }, saveAsync);

        (await AllStoresAsync()).Single(store => store.Id == storeId).Name.ShouldBe("Store b-main");
    }

    [Fact]
    public async Task Changing_a_store_with_no_tenant_set_is_refused()
    {
        var storeId = await AddStoreAsync(_tenantA, "a-main");

        await ShouldBeRefusedAsync<CrossTenantWriteException>(null, async db =>
        {
            var store = await db.Stores.IgnoreTenantFilter().SingleAsync(TestContext.Current.CancellationToken);
            store.Name = "Changed by the platform";
        });

        (await AllStoresAsync()).Single(store => store.Id == storeId).Name.ShouldBe("Store a-main");
    }

    [Fact]
    public async Task Deleting_another_tenants_store_is_refused()
    {
        var storeId = await AddStoreAsync(_tenantB, "b-main");

        await ShouldBeRefusedAsync<CrossTenantWriteException>(_tenantA, async db =>
            db.Stores.Remove(await db.Stores.IgnoreTenantFilter().SingleAsync(TestContext.Current.CancellationToken)));

        (await AllStoresAsync()).Select(store => store.Id).ShouldBe([storeId]);
    }

    [Fact]
    public async Task Updating_another_tenants_store_from_a_detached_copy_is_refused()
    {
        var storeId = await AddStoreAsync(_tenantB, "b-main");

        await ShouldBeRefusedAsync<CrossTenantWriteException>(_tenantA, db =>
        {
            db.Stores.Update(new Store { Id = storeId, TenantId = _tenantB, Slug = "b-main", Name = "Taken over", TimeZone = "UTC", TaxMarket = Market.US });
            return Task.CompletedTask;
        });

        (await AllStoresAsync()).Single().Name.ShouldBe("Store b-main");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_detached_copy_that_names_the_scope_tenant_cannot_reach_another_tenants_store(bool delete)
    {
        var storeId = await AddStoreAsync(_tenantB, "b-main");
        var rowVersion = (await AllStoresAsync()).Single().RowVersion;

        await ShouldBeRefusedAsync<DbUpdateConcurrencyException>(_tenantA, db =>
        {
            var forged = new Store { Id = storeId, TenantId = _tenantA, Slug = "b-main", Name = "Taken over", TimeZone = "UTC", TaxMarket = Market.US };
            db.Stores.Attach(forged);
            db.Entry(forged).Property(row => row.RowVersion).OriginalValue = rowVersion;
            if (delete)
            {
                db.Stores.Remove(forged);
            }
            else
            {
                db.Entry(forged).Property(row => row.Name).IsModified = true;
            }

            return Task.CompletedTask;
        });

        var store = (await AllStoresAsync()).Single();
        store.Id.ShouldBe(storeId);
        store.Name.ShouldBe("Store b-main");
    }

    [Fact]
    public async Task Moving_a_store_to_another_tenant_is_refused()
    {
        var storeId = await AddStoreAsync(_tenantA, "a-main");

        await ShouldBeRefusedAsync<InvalidOperationException>(_tenantA, async db =>
        {
            var store = await db.Stores.SingleAsync(TestContext.Current.CancellationToken);

            Should.Throw<InvalidOperationException>(() => db.Entry(store).Property(row => row.TenantId).CurrentValue = _tenantB)
                .Message.ShouldContain("is part of a key");
        });

        (await AllStoresAsync()).Single(store => store.Id == storeId).TenantId.ShouldBe(_tenantA);
    }

    [Fact]
    public async Task A_bulk_update_from_one_tenant_leaves_the_other_tenants_stores_alone()
    {
        await AddStoreAsync(_tenantA, "a-main");
        await AddStoreAsync(_tenantB, "b-main");

        var updated = await InTenantAsync(_tenantA, db => db.Stores.ExecuteUpdateAsync(
            setters => setters.SetProperty(store => store.Name, "Renamed"),
            TestContext.Current.CancellationToken));

        updated.ShouldBe(1);
        (await AllStoresAsync()).OrderBy(store => store.Slug).Select(store => store.Name).ShouldBe(["Renamed", "Store b-main"]);
    }

    [Fact]
    public async Task Archived_stores_are_hidden()
    {
        await AddStoreAsync(_tenantA, "a-main");
        await AddStoreAsync(_tenantA, "a-old", archived: true);

        (await SlugsAsync(_tenantA, stores => stores)).ShouldBe(["a-main"]);
    }

    [Fact]
    public async Task Ignoring_the_tenant_filter_reads_every_tenant_and_still_hides_archived_stores()
    {
        await AddEveryKindOfStoreAsync();

        (await SlugsAsync(_tenantA, stores => stores.IgnoreTenantFilter())).ShouldBe(["a-main", "b-main"]);
    }

    [Fact]
    public async Task Ignoring_the_tenant_filter_with_no_tenant_set_reads_every_tenant()
    {
        await AddEveryKindOfStoreAsync();

        (await SlugsAsync(null, stores => stores.IgnoreTenantFilter())).ShouldBe(["a-main", "b-main"]);
    }

    [Fact]
    public async Task Ignoring_the_tenant_filter_in_a_subquery_turns_it_off_for_the_whole_query()
    {
        await AddStoreAsync(_tenantA, "shared");
        await AddStoreAsync(_tenantB, "shared");

        var slugs = await InTenantAsync(_tenantA, db =>
        {
            var everyTenant = db.Stores.IgnoreTenantFilter();
            return db.Stores
                .Where(store => everyTenant.Any(other => other.Slug == store.Slug && other.Id != store.Id))
                .Select(store => store.Slug)
                .ToListAsync(TestContext.Current.CancellationToken);
        });

        slugs.ShouldBe(["shared", "shared"]);
    }

    [Fact]
    public async Task Including_archived_stores_shows_only_the_scope_tenants()
    {
        await AddEveryKindOfStoreAsync();

        (await SlugsAsync(_tenantA, stores => stores.IncludeArchived())).ShouldBe(["a-main", "a-old"]);
    }

    private static Store NewStore(string slug, Guid tenantId = default) => new()
    {
        TenantId = tenantId,
        Slug = slug,
        Name = $"Store {slug}",
        TimeZone = "America/New_York",
        TaxMarket = Market.US,
    };

    private async Task AddEveryKindOfStoreAsync()
    {
        await AddStoreAsync(_tenantA, "a-main");
        await AddStoreAsync(_tenantA, "a-old", archived: true);
        await AddStoreAsync(_tenantB, "b-main");
        await AddStoreAsync(_tenantB, "b-old", archived: true);
    }

    private Task<Guid> AddStoreAsync(Guid tenantId, string slug, bool archived = false) => InTenantAsync(tenantId, async db =>
    {
        var store = NewStore(slug);
        store.ArchivedAtUtc = archived ? _archivedAt : null;
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private Task<List<string>> SlugsAsync(Guid? tenantId, Func<IQueryable<Store>, IQueryable<Store>> query) =>
        InTenantAsync(tenantId, db => query(db.Stores)
            .OrderBy(store => store.Slug)
            .Select(store => store.Slug)
            .ToListAsync(TestContext.Current.CancellationToken));

    /// <summary>Every store row, archived or not, read without any filter.</summary>
    private Task<List<Store>> AllStoresAsync() =>
        InTenantAsync(null, db => db.Stores.IgnoreQueryFilters([QueryFilters.Tenant, QueryFilters.Archived]).AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken));

    private async Task ShouldBeRefusedAsync<TException>(Guid? tenantId, Func<DemoDbContext, Task> change, bool saveAsync = true)
        where TException : Exception
    {
        await using var scope = _services.CreateAsyncScope();
        var db = Db(scope, tenantId);
        await change(db);

        if (saveAsync)
        {
            await Should.ThrowAsync<TException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        }
        else
        {
            Should.Throw<TException>(() => db.SaveChanges());
        }
    }

    private async Task<T> InTenantAsync<T>(Guid? tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(Db(scope, tenantId));
    }

    private static DemoDbContext Db(AsyncServiceScope scope, Guid? tenantId)
    {
        if (tenantId is { } id)
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        }

        return scope.ServiceProvider.GetRequiredService<DemoDbContext>();
    }
}
