using System.Data.Common;
using Demo.Data.Connections;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.IntegrationTests.Connections;

public sealed class FactoryConnectionInterceptorTests
{
    private readonly StubFactory _factory = new();

    [Fact]
    public void A_context_without_a_connection_string_gets_the_main_connection()
    {
        Creating(null).Result.ShouldBeSameAs(_factory.Main);
    }

    [Theory]
    [InlineData("Server=main-host;Initial Catalog=master")]
    [InlineData("Server=main-host;Database=MASTER")]
    public void EF_asking_for_master_gets_the_factory_master_connection(string connectionString)
    {
        Creating(connectionString).Result.ShouldBeSameAs(_factory.Master);
    }

    [Fact]
    public void Any_other_connection_string_is_left_to_EF()
    {
        Creating("Server=main-host;Database=Other").HasResult.ShouldBeFalse();
    }

    private InterceptionResult<DbConnection> Creating(string? connectionString) =>
        new FactoryConnectionInterceptor(_factory).ConnectionCreating(
            new ConnectionCreatingEventData(null!, (_, _) => string.Empty, null, connectionString, Guid.NewGuid(), DateTimeOffset.UtcNow),
            default);

    private sealed class StubFactory : IDbConnectionFactory
    {
        public DbConnection Main { get; } = new SqlConnection();

        public DbConnection Master { get; } = new SqlConnection();

        public DbConnection Create(string databaseKey, DatabaseLogin login = DatabaseLogin.App) => databaseKey == DatabaseKeys.Main ? Main : throw new ArgumentOutOfRangeException(nameof(databaseKey));

        public string ConnectionString(string databaseKey, DatabaseLogin login = DatabaseLogin.App) => throw new NotSupportedException();

        public DbConnection CreateMaster(string databaseKey) => databaseKey == DatabaseKeys.Main ? Master : throw new ArgumentOutOfRangeException(nameof(databaseKey));

        public Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken, DatabaseLogin login = DatabaseLogin.App) => throw new NotSupportedException();
    }
}
