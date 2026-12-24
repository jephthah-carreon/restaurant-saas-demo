using Demo.Data;
using Demo.Data.Conventions;
using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Identity;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.ValueGeneration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.UnitTests.Data;

public sealed class DemoDbContextModelTests : IDisposable
{
    /// <summary>Rows looked up across tenants: by their global account, and payments by the id a webhook brings.</summary>
    private static readonly (Type Table, string Column)[] _crossTenantIndexes =
    [
        (typeof(Membership), nameof(Membership.UserId)), (typeof(PasswordReset), nameof(PasswordReset.UserId)), (typeof(Payment), nameof(Payment.Provider)),
        // The job that keeps the sales summaries asks what changed in every restaurant.
        (typeof(Order), nameof(Order.RowVersion)), (typeof(Refund), nameof(Refund.RowVersion)),
    ];

    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;
    private readonly DemoDbContext _db;

    public DemoDbContextModelTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Demo", "Server=model-only;Database=Demo")])
                .Build())
            .AddDemoData()
            .BuildServiceProvider();
        _scope = _services.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<DemoDbContext>();
    }

    private IModel Model => _db.GetService<IDesignTimeModel>().Model;

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }

    [Fact]
    public void Enums_are_stored_as_short_strings()
    {
        var enums = Properties().Where(property => property.ClrType.UnwrapNullable().IsEnum).ToList();

        enums.ShouldNotBeEmpty();
        enums.ShouldAllBe(property =>
            property.GetProviderClrType() == typeof(string) && property.GetColumnType() == "varchar(32)");
    }

    [Fact]
    public void Times_are_utc_datetime2_columns_named_for_utc()
    {
        var times = Properties().Where(property => property.ClrType.UnwrapNullable() == typeof(DateTime)).ToList();

        times.ShouldNotBeEmpty();
        times.ShouldAllBe(property => property.GetColumnType() == "datetime2"
            && property.GetValueConverter() is UtcDateTimeConverter
            && property.Name.EndsWith("Utc", StringComparison.Ordinal));
    }

    [Fact]
    public void Times_read_back_as_utc()
    {
        var stored = new DateTime(2026, 12, 6, 8, 0, 0, DateTimeKind.Unspecified);

        var read = (DateTime)new UtcDateTimeConverter().ConvertFromProvider(stored)!;

        read.ShouldBe(stored);
        read.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public void Local_times_are_stored_as_utc()
    {
        var local = new DateTime(2026, 12, 6, 16, 0, 0, DateTimeKind.Local);

        var stored = (DateTime)new UtcDateTimeConverter().ConvertToProvider(local)!;

        stored.ShouldBe(local.ToUniversalTime());
    }

    [Fact]
    public void Editable_tables_carry_a_row_version()
    {
        var editable = Model.GetEntityTypes()
            .Where(entityType => typeof(IHasStandardColumns).IsAssignableFrom(entityType.ClrType))
            .ToList();

        editable.ShouldNotBeEmpty();
        editable.ShouldAllBe(entityType => entityType.FindProperty(nameof(IHasStandardColumns.RowVersion))!.IsConcurrencyToken
            && entityType.FindProperty(nameof(IHasStandardColumns.RowVersion))!.GetColumnType() == "rowversion");
    }

    [Fact]
    public void Generated_guid_keys_use_the_sql_server_sequential_generator()
    {
        var selector = _db.GetService<IValueGeneratorSelector>();
        var keys = _db.Model.GetEntityTypes()
            .Select(entityType => entityType.FindPrimaryKey()?.Properties ?? [])
            .Where(properties => properties.Count == 1)
            .Select(properties => properties[0])
            .Where(property => property.ClrType == typeof(Guid) && property.ValueGenerated == ValueGenerated.OnAdd)
            .ToList();

        keys.ShouldNotBeEmpty();
        foreach (var key in keys)
        {
            selector.TrySelect(key, key.DeclaringType, out var generator).ShouldBeTrue();
            generator.ShouldBeOfType<SequentialGuidValueGenerator>();
        }
    }

    [Fact]
    public void Every_table_is_in_an_agreed_schema()
    {
        string[] schemas = [Schemas.App, Schemas.Identity, Schemas.Platform, Schemas.Audit, Schemas.Reporting, Schemas.Operations];

        Model.GetEntityTypes().ShouldAllBe(entityType => schemas.Contains(entityType.GetSchema() ?? entityType.GetViewSchema()));
    }

    [Fact]
    public void Tenant_owned_tables_have_the_tenant_filter_key_token_and_a_foreign_key_that_does_not_cascade()
    {
        var owned = EntityTypes<ITenantOwned>().Where(entityType => entityType.GetViewName() is null).ToList();

        owned.ShouldNotBeEmpty();
        foreach (var entityType in owned)
        {
            var tenantId = entityType.FindProperty(nameof(ITenantOwned.TenantId))!;
            var tenantKey = entityType.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(Tenant));

            entityType.FindDeclaredQueryFilter(QueryFilters.Tenant).ShouldNotBeNull(entityType.DisplayName());
            tenantId.IsConcurrencyToken.ShouldBeTrue(entityType.DisplayName());
            var primaryKey = entityType.FindPrimaryKey()!;
            if (primaryKey.Properties.Contains(tenantId))
            {
                primaryKey.Properties[0].ShouldBe(tenantId, entityType.DisplayName());
            }
            else
            {
                entityType.FindKey([tenantId, .. primaryKey.Properties]).ShouldNotBeNull(entityType.DisplayName());
            }
            tenantKey.Properties.ShouldBe([tenantId]);
            tenantKey.DeleteBehavior.ShouldBe(DeleteBehavior.NoAction);
        }
    }

    [Fact]
    public void Views_have_the_tenant_and_store_filters_and_no_key()
    {
        var views = Model.GetEntityTypes().Where(entityType => entityType.GetViewName() is not null).ToList();

        views.ShouldNotBeEmpty();
        views.ShouldAllBe(view => view.FindPrimaryKey() == null && view.GetViewSchema() == Schemas.Reporting
            && view.FindDeclaredQueryFilter(QueryFilters.Tenant) != null && view.FindDeclaredQueryFilter(QueryFilters.StoreScope) != null);
    }

    [Fact]
    public void Tenant_hosts_are_a_platform_catalog_with_unique_hosts_and_one_primary_per_tenant()
    {
        var hosts = Model.FindEntityType(typeof(TenantHost))!;
        var tenantKey = hosts.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(Tenant));

        hosts.GetSchema().ShouldBe(Schemas.Platform);
        hosts.GetDeclaredQueryFilters().ShouldBeEmpty();
        hosts.FindProperty(nameof(TenantHost.Host))!.IsUnicode().ShouldBe(false);
        hosts.GetIndexes().Select(index => (index.Properties[0].Name, index.IsUnique, index.GetFilter())).ShouldBe(
            [(nameof(TenantHost.Host), true, null), (nameof(TenantHost.TenantId), true, "[IsPrimary] = 1")],
            ignoreOrder: true);
        tenantKey.DeleteBehavior.ShouldBe(DeleteBehavior.NoAction);
    }

    [Fact]
    public void User_sessions_are_tenant_operations_rows_of_one_membership_without_standard_columns()
    {
        var sessions = Model.FindEntityType(typeof(UserSession))!;
        var membershipKey = sessions.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(Membership));

        sessions.GetSchema().ShouldBe(Schemas.Operations);
        typeof(ITenantOwned).IsAssignableFrom(sessions.ClrType).ShouldBeTrue();
        typeof(IHasStandardColumns).IsAssignableFrom(sessions.ClrType).ShouldBeFalse();
        membershipKey.Properties.Select(property => property.Name)
            .ShouldBe([nameof(UserSession.TenantId), nameof(UserSession.MembershipId)]);
        membershipKey.DeleteBehavior.ShouldBe(DeleteBehavior.NoAction);
        sessions.GetIndexes().Select(index => string.Join(",", index.Properties.Select(property => property.Name)))
            .ShouldContain($"{nameof(UserSession.TenantId)},{nameof(UserSession.MembershipId)}");
        sessions.FindProperty(nameof(UserSession.Device))!.GetMaxLength().ShouldBe(UserSession.MaxDeviceLength);
    }

    [Fact]
    public void Tenant_owned_indexes_lead_with_the_tenant()
    {
        var indexes = EntityTypes<ITenantOwned>()
            .SelectMany(entityType => entityType.GetIndexes())
            .Where(index => !_crossTenantIndexes.Contains((index.DeclaringEntityType.ClrType, index.Properties[0].Name)))
            .ToList();

        indexes.ShouldNotBeEmpty();
        indexes.ShouldAllBe(index => index.Properties[0].Name == nameof(ITenantOwned.TenantId));
    }

    [Fact]
    public void Links_between_tenant_tables_include_the_tenant()
    {
        var links = EntityTypes<ITenantOwned>()
            .SelectMany(entityType => entityType.GetForeignKeys())
            .Where(key => typeof(ITenantOwned).IsAssignableFrom(key.PrincipalEntityType.ClrType))
            .ToList();

        links.ShouldNotBeEmpty();
        links.ShouldAllBe(key => key.Properties[0].Name == nameof(ITenantOwned.TenantId)
            && key.PrincipalKey.Properties[0].Name == nameof(ITenantOwned.TenantId));
    }

    [Fact]
    public void A_context_without_identitys_store_version_refuses_to_build_its_model()
    {
        using var db = new DemoDbContext(new DbContextOptionsBuilder<DemoDbContext>()
            .UseSqlServer("Server=model-only;Database=Demo")
            .Options, new TenantContext());

        Should.Throw<InvalidOperationException>(() => db.Model).Message.ShouldStartWith("Identity built its tables without passkeys");
    }

    [Fact]
    public void Archivable_tables_have_the_archive_filter()
    {
        var archivable = EntityTypes<IArchivable>();

        archivable.ShouldNotBeEmpty();
        archivable.ShouldAllBe(entityType => entityType.FindDeclaredQueryFilter(QueryFilters.Archived) != null);
    }

    [Fact]
    public void The_migrations_match_the_model()
    {
        _db.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    private List<IEntityType> EntityTypes<T>() =>
        [.. Model.GetEntityTypes().Where(entityType => typeof(T).IsAssignableFrom(entityType.ClrType))];

    private IEnumerable<IProperty> Properties() => Model.GetEntityTypes().SelectMany(entityType => entityType.GetProperties());
}

internal static class TypeExtensions
{
    public static Type UnwrapNullable(this Type type) => Nullable.GetUnderlyingType(type) ?? type;
}
