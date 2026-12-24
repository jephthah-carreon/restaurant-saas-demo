using Demo.Data;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.UnitTests.Data;

public sealed class EditionAwareMigrationsTests : IDisposable
{
    private const string OnlineAnnotation = "SqlServer:Online";

    private readonly ServiceProvider _services = new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Demo", "Server=model-only;Database=Demo")])
            .Build())
        .AddDemoData()
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private readonly IServiceScope _scope;

    public EditionAwareMigrationsTests() => _scope = _services.CreateScope();

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }

    [Fact]
    public void An_online_index_is_built_online_only_on_editions_that_support_it()
    {
        var sql = Generate(Index(online: true));

        sql.ShouldBe("""
            IF CAST(SERVERPROPERTY('EngineEdition') AS int) IN (3, 5, 8)
                EXEC(N'CREATE INDEX [IX_Tenant_Name] ON [platform].[Tenant] ([Name]) WHERE [Status] = ''Active'' WITH (ONLINE = ON)')
            ELSE
                EXEC(N'CREATE INDEX [IX_Tenant_Name] ON [platform].[Tenant] ([Name]) WHERE [Status] = ''Active''');

            """);
    }

    [Fact]
    public void A_columnstore_index_is_built_online_only_on_editions_that_support_it()
    {
        var migration = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        migration.CreateColumnstoreIndex("NCCI_Order", "app", "Order", ["TenantId", "TotalMinor"]);

        Generate(migration.Operations.Single().ShouldBeOfType<CreateIndexOperation>()).ShouldBe("""
            IF CAST(SERVERPROPERTY('EngineEdition') AS int) IN (3, 5, 8)
                EXEC(N'CREATE NONCLUSTERED COLUMNSTORE INDEX [NCCI_Order] ON [app].[Order] ([TenantId], [TotalMinor]) WITH (ONLINE = ON)')
            ELSE
                EXEC(N'CREATE NONCLUSTERED COLUMNSTORE INDEX [NCCI_Order] ON [app].[Order] ([TenantId], [TotalMinor])');

            """);
    }

    [Fact]
    public void An_index_not_marked_online_is_built_the_plain_way()
    {
        var sql = Generate(Index(online: false));

        sql.ShouldBe("""
            CREATE INDEX [IX_Tenant_Name] ON [platform].[Tenant] ([Name]) WHERE [Status] = 'Active';

            """);
    }

    [Fact]
    public void Generating_an_online_index_leaves_the_operation_online()
    {
        var operation = Index(online: true);

        Generate(operation).ShouldBe(Generate(operation));
        operation[OnlineAnnotation].ShouldBe(true);
    }

    private static CreateIndexOperation Index(bool online)
    {
        var operation = new CreateIndexOperation
        {
            Name = "IX_Tenant_Name",
            Schema = "platform",
            Table = "Tenant",
            Columns = ["Name"],
            Filter = "[Status] = 'Active'",
        };
        if (online)
        {
            operation[OnlineAnnotation] = true;
        }

        return operation;
    }

    private string Generate(CreateIndexOperation operation)
    {
        var db = _scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        return db.GetService<IMigrationsSqlGenerator>().Generate([operation], db.Model).Single().CommandText
            .ReplaceLineEndings("\n");
    }
}
