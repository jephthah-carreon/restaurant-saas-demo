namespace Demo.IntegrationTests.Sql;

[CollectionDefinition(Name)]
public sealed class SqlServerCollectionDefinition : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
