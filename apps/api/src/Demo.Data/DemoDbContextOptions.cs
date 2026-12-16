using Demo.Data.Connections;
using Demo.Data.Migrating;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Demo.Data;

internal static class DemoDbContextOptions
{
    public static DbContextOptionsBuilder Configure(
        DbContextOptionsBuilder options, IDbConnectionFactory connections, DatabaseLoginContext? login = null) =>
        options.UseSqlServer()
            .AddInterceptors(new FactoryConnectionInterceptor(connections, login), new TenantSessionInterceptor())
            .ReplaceService<IMigrationsSqlGenerator, EditionAwareMigrationsSqlGenerator>();

    /// <summary>
    /// Identity builds its tables from these options, read from the application's services: schema Version 3 adds
    /// passkeys. Every host and the migration tools apply this, so all of them build the same model.
    /// </summary>
    public static void ConfigureIdentityStore(StoreOptions stores) =>
        stores.SchemaVersion = IdentitySchemaVersions.Version3;
}
