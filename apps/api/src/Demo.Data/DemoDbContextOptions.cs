using Demo.Data.Connections;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Demo.Data;

internal static class DemoDbContextOptions
{
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, IDbConnectionFactory connections) =>
        options.UseSqlServer()
            .AddInterceptors(new FactoryConnectionInterceptor(connections))
            .ReplaceService<IMigrationsSqlGenerator, EditionAwareMigrationsSqlGenerator>();
}
