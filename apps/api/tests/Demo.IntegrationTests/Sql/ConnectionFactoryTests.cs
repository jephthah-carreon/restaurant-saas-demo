using System.Collections.Concurrent;
using System.Data.Common;
using Demo.Data;
using Demo.Data.Connections;
using Demo.Data.Locking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class ConnectionFactoryTests(SqlServerFixture sql)
{
    [Fact]
    public async Task Ef_raw_sql_and_the_catalog_all_take_their_connection_from_the_factory()
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddSingleton(provider => new RecordingConnectionFactory(
                new SqlConnectionFactory(provider.GetRequiredService<IConfiguration>())))
            .AddSingleton<IDbConnectionFactory>(provider => provider.GetRequiredService<RecordingConnectionFactory>()));
        var recorder = services.GetRequiredService<RecordingConnectionFactory>();

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            await db.Tenants.CountAsync(TestContext.Current.CancellationToken);
            db.Database.GetDbConnection().ShouldBeSameAs(recorder.Created.Single());
        }

        await using (await new SqlAppLock(recorder).TryAcquireAsync("factory:probe", TestContext.Current.CancellationToken))
        {
        }

        await services.GetRequiredService<ITenantCatalog>().GetPlacementAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        recorder.Keys.ShouldBe([DatabaseKeys.Main, DatabaseKeys.Main, DatabaseKeys.Main]);
    }

    private sealed class RecordingConnectionFactory(IDbConnectionFactory inner) : IDbConnectionFactory
    {
        private readonly ConcurrentQueue<(string Key, DbConnection Connection)> _calls = new();

        public IEnumerable<string> Keys => _calls.Select(call => call.Key);

        public IEnumerable<DbConnection> Created => _calls.Select(call => call.Connection);

        public DbConnection Create(string databaseKey)
        {
            var connection = inner.Create(databaseKey);
            _calls.Enqueue((databaseKey, connection));
            return connection;
        }
    }
}
