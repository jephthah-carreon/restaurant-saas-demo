using Demo.Data.Connections;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data;

internal static class DemoDbContextOptions
{
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, IDbConnectionFactory connections) =>
        options.UseSqlServer(connections.Create(DatabaseKeys.Main), contextOwnsConnection: true);
}
