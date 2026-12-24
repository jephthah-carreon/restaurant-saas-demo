using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MigrationTests(SqlServerFixture sql)
{
    [Fact]
    public async Task The_migrated_database_has_every_schema()
    {
        var schemas = await ReadAsync("""
            SELECT name FROM sys.schemas
            WHERE name IN ('app', 'identity', 'platform', 'audit', 'rpt', 'ops')
            """);

        schemas.ShouldBe(["app", "identity", "platform", "audit", "rpt", "ops"], ignoreOrder: true);
    }

    [Fact]
    public async Task The_tenant_table_has_the_agreed_columns()
    {
        var columns = await ColumnsAsync("Tenant");

        columns.ShouldBe(
        [
            "Id uniqueidentifier NOT NULL",
            "Slug varchar(63) NOT NULL",
            "Name nvarchar(200) NOT NULL",
            "Market varchar(32) NOT NULL",
            "Currency char(3) NOT NULL",
            "Status varchar(32) NOT NULL",
            "IsSeeded bit NOT NULL",
            "CreatedAtUtc datetime2 NOT NULL",
            "CreatedBy uniqueidentifier NULL",
            "UpdatedAtUtc datetime2 NOT NULL",
            "UpdatedBy uniqueidentifier NULL",
            "RowVersion timestamp NOT NULL",
            "DeletedAtUtc datetime2 NULL",
            "TimeZone varchar(64) NOT NULL",
            "DisabledFeatures nvarchar(-1) NOT NULL",
            "PlanKey varchar(32) NOT NULL",
            "VisitorId uniqueidentifier NULL",
        ]);
    }

    [Fact]
    public async Task The_placement_table_has_the_agreed_columns()
    {
        var columns = await ColumnsAsync("TenantPlacement");

        columns.ShouldBe(
        [
            "TenantId uniqueidentifier NOT NULL",
            "DatabaseKey varchar(32) NOT NULL",
            "Region varchar(32) NOT NULL",
            "Tier varchar(32) NOT NULL",
            "State varchar(32) NOT NULL",
            "CreatedAtUtc datetime2 NOT NULL",
            "CreatedBy uniqueidentifier NULL",
            "UpdatedAtUtc datetime2 NOT NULL",
            "UpdatedBy uniqueidentifier NULL",
            "RowVersion timestamp NOT NULL",
        ]);
    }

    [Fact]
    public async Task Tenant_slugs_and_visitors_are_unique()
    {
        var indexes = await ReadAsync("""
            SELECT i.name FROM sys.indexes AS i
            WHERE i.object_id = OBJECT_ID('platform.Tenant') AND i.is_unique = 1 AND i.is_primary_key = 0
            """);

        indexes.ShouldBe(["IX_Tenant_Slug", "IX_Tenant_VisitorId"]);
    }

    [Fact]
    public async Task The_store_table_has_the_agreed_columns()
    {
        var columns = await ColumnsAsync("Store", "app");

        columns.ShouldBe(
        [
            "Id uniqueidentifier NOT NULL",
            "TenantId uniqueidentifier NOT NULL",
            "Slug varchar(63) NOT NULL",
            "Name nvarchar(200) NOT NULL",
            "TimeZone varchar(64) NOT NULL",
            "CloseoutHour int NOT NULL",
            "Status varchar(32) NOT NULL",
            "ArchivedAtUtc datetime2 NULL",
            "CreatedAtUtc datetime2 NOT NULL",
            "CreatedBy uniqueidentifier NULL",
            "UpdatedAtUtc datetime2 NOT NULL",
            "UpdatedBy uniqueidentifier NULL",
            "RowVersion timestamp NOT NULL",
            "TaxMarket varchar(32) NOT NULL",
            "PreviousCloseoutHour int NULL",
            "PreviousTimeZone varchar(64) NULL",
            "TradingDayChangesOn date NULL",
        ]);
    }

    [Fact]
    public async Task Store_indexes_are_the_unique_tenant_key_and_slug_only()
    {
        var indexes = await ReadAsync("""
            SELECT i.name + ' (' + STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal) + ')'
                + CASE i.is_unique WHEN 1 THEN ' unique' ELSE '' END
            FROM sys.indexes AS i
            JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID('app.Store') AND i.is_primary_key = 0
            GROUP BY i.name, i.is_unique
            """);

        indexes.ShouldBe(["AK_Store_TenantId_Id (TenantId, Id) unique", "IX_Store_TenantId_Slug (TenantId, Slug) unique"], ignoreOrder: true);
    }

    [Fact]
    public async Task Deleting_a_tenant_never_cascades_to_its_stores()
    {
        var foreignKeys = await ReadAsync("""
            SELECT fk.name + ' ' + fk.delete_referential_action_desc COLLATE DATABASE_DEFAULT
            FROM sys.foreign_keys AS fk
            WHERE fk.parent_object_id = OBJECT_ID('app.Store')
            """);

        foreignKeys.ShouldBe(["FK_Store_Tenant_TenantId NO_ACTION"]);
    }

    private Task<List<string>> ColumnsAsync(string table, string schema = "platform") => ReadAsync($"""
        SELECT COLUMN_NAME + ' ' + DATA_TYPE
            + CASE WHEN CHARACTER_MAXIMUM_LENGTH IS NULL THEN '' ELSE '(' + CAST(CHARACTER_MAXIMUM_LENGTH AS varchar(10)) + ')' END
            + CASE IS_NULLABLE WHEN 'YES' THEN ' NULL' ELSE ' NOT NULL' END
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE TABLE_SCHEMA = '{schema}' AND TABLE_NAME = '{table}'
        ORDER BY ORDINAL_POSITION
        """);

    private async Task<List<string>> ReadAsync(string query)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
