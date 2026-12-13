using Demo.Data.Connections;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Data;

/// <summary>
/// Builds the context for <c>dotnet ef</c> and the migration bundle. The connection string comes from
/// <c>ConnectionStrings__Demo</c>; without it, a local placeholder lets <c>migrations add</c> run, which never connects.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DemoDbContext>
{
    private const string Placeholder = "Server=localhost;Database=Demo;Integrated Security=True;TrustServerCertificate=True";

    public DemoDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new($"ConnectionStrings:{DatabaseKeys.ConnectionStringName(DatabaseKeys.Main)}", Placeholder)])
            .AddEnvironmentVariables()
            .Build();

        var options = new DbContextOptionsBuilder<DemoDbContext>();
        DemoDbContextOptions.Configure(options, new SqlConnectionFactory(configuration))
            .UseApplicationServiceProvider(new ServiceCollection()
                .Configure<IdentityOptions>(identity => DemoDbContextOptions.ConfigureIdentityStore(identity.Stores))
                .BuildServiceProvider());
        return new DemoDbContext(options.Options, new TenantContext());
    }
}
