using Demo.Data.Connections;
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

    private static SqlConnectionFactory Factory(string? mainConnectionString) => new(new ConfigurationBuilder()
        .AddInMemoryCollection([new("ConnectionStrings:Demo", mainConnectionString)])
        .Build());
}
