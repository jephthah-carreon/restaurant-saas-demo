using Demo.Data;
using Demo.Data.Conventions;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Demo.UnitTests.Data;

public sealed class DemoDbContextModelTests : IDisposable
{
    private readonly DemoDbContext _db = new(new DbContextOptionsBuilder<DemoDbContext>()
        .UseSqlServer("Server=model-only;Database=Demo")
        .Options, new TenantContext());

    private IModel Model => _db.GetService<IDesignTimeModel>().Model;

    public void Dispose() => _db.Dispose();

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
            .Select(entityType => entityType.FindPrimaryKey()!.Properties.Single())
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

        Model.GetEntityTypes().ShouldAllBe(entityType => schemas.Contains(entityType.GetSchema()));
    }

    [Fact]
    public void Tenant_owned_tables_have_the_tenant_filter_key_token_and_a_foreign_key_that_does_not_cascade()
    {
        var owned = EntityTypes<ITenantOwned>();

        owned.ShouldNotBeEmpty();
        foreach (var entityType in owned)
        {
            var tenantId = entityType.FindProperty(nameof(ITenantOwned.TenantId))!;
            var tenantKey = entityType.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(Tenant));

            entityType.FindDeclaredQueryFilter(QueryFilters.Tenant).ShouldNotBeNull(entityType.DisplayName());
            tenantId.IsConcurrencyToken.ShouldBeTrue(entityType.DisplayName());
            entityType.FindKey([tenantId, .. entityType.FindPrimaryKey()!.Properties]).ShouldNotBeNull(entityType.DisplayName());
            tenantKey.Properties.ShouldBe([tenantId]);
            tenantKey.DeleteBehavior.ShouldBe(DeleteBehavior.NoAction);
        }
    }

    [Fact]
    public void Tenant_owned_indexes_lead_with_the_tenant()
    {
        var indexes = EntityTypes<ITenantOwned>().SelectMany(entityType => entityType.GetIndexes()).ToList();

        indexes.ShouldNotBeEmpty();
        indexes.ShouldAllBe(index => index.Properties[0].Name == nameof(ITenantOwned.TenantId));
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
