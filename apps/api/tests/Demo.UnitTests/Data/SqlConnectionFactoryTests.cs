using Demo.Data.Connections;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Demo.UnitTests.Data;

public sealed class SqlConnectionFactoryTests
{
    private const string MainConnectionString = "Server=main-host;Database=Demo";

    [Fact]
    public void The_main_key_uses_the_demo_connection_string()
    {
        using var connection = Factory(MainConnectionString).Create(DatabaseKeys.Main);

        connection.ConnectionString.ShouldBe(MainConnectionString);
        connection.State.ShouldBe(System.Data.ConnectionState.Closed);
    }

    [Fact]
    public void The_master_connection_targets_master_on_the_same_server_with_the_same_credentials()
    {
        using var connection = Factory("Server=main-host;Database=Demo;User ID=app;Password=secret").CreateMaster(DatabaseKeys.Main);

        var master = new SqlConnectionStringBuilder(connection.ConnectionString);
        master.InitialCatalog.ShouldBe("master");
        master.DataSource.ShouldBe("main-host");
        master.UserID.ShouldBe("app");
        master.Password.ShouldBe("secret");
        connection.State.ShouldBe(System.Data.ConnectionState.Closed);
    }

    [Fact]
    public void The_master_connection_drops_an_attached_database_file()
    {
        using var connection = Factory(@"Server=main-host;Database=Demo;AttachDbFilename=C:\data\demo.mdf").CreateMaster(DatabaseKeys.Main);

        new SqlConnectionStringBuilder(connection.ConnectionString).AttachDBFilename.ShouldBeEmpty();
    }

    [Fact]
    public void The_master_connection_refuses_an_unknown_key()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Factory(MainConnectionString).CreateMaster("perf"))
            .ParamName.ShouldBe("databaseKey");
    }

    [Fact]
    public void An_unknown_key_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Factory(MainConnectionString).Create("perf"))
            .ParamName.ShouldBe("databaseKey");
    }

    [Fact]
    public void A_missing_connection_string_is_reported_by_name()
    {
        Should.Throw<InvalidOperationException>(() => Factory(null).Create(DatabaseKeys.Main))
            .Message.ShouldBe("ConnectionStrings:Demo is not set.");
    }

    [Fact]
    public void The_platform_login_uses_its_own_connection_string()
    {
        using var connection = Factory(MainConnectionString, PlatformConnectionString).Create(DatabaseKeys.Main, DatabaseLogin.Platform);

        connection.ConnectionString.ShouldBe(PlatformConnectionString);
    }

    [Fact]
    public void A_missing_platform_connection_string_is_reported_and_never_replaced_by_the_main_one()
    {
        Should.Throw<InvalidOperationException>(() => Factory(MainConnectionString).Create(DatabaseKeys.Main, DatabaseLogin.Platform))
            .Message.ShouldBe("ConnectionStrings:DemoPlatform is not set.");
    }

    private const string PlatformConnectionString = "Server=main-host;Database=Demo;User ID=platform";

    private static SqlConnectionFactory Factory(string? mainConnectionString, string? platformConnectionString = null) => new(new ConfigurationBuilder()
        .AddInMemoryCollection([new("ConnectionStrings:Demo", mainConnectionString), new("ConnectionStrings:DemoPlatform", platformConnectionString)])
        .Build());
}
