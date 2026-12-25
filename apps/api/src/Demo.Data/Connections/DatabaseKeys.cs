using System.Collections.Frozen;

namespace Demo.Data.Connections;

/// <summary>The databases the platform knows, by the key the tenant catalog stores.</summary>
public static class DatabaseKeys
{
    /// <summary>The main database: the catalog and every shared-tier tenant.</summary>
    public const string Main = "main";

    /// <summary>The database of the performance restaurant, apart from the others so its queries can't slow theirs (D13.1).</summary>
    public const string Performance = "performance";

    private static readonly FrozenDictionary<string, string> _connectionStringNames =
        new Dictionary<string, string> { [Main] = "Demo", [Performance] = "DemoPerformance" }.ToFrozenDictionary();

    /// <summary>The name under <c>ConnectionStrings</c> that holds the key's connection string for the login.</summary>
    public static string ConnectionStringName(string databaseKey, DatabaseLogin login = DatabaseLogin.App) =>
        _connectionStringNames.TryGetValue(databaseKey, out var name)
            ? login == DatabaseLogin.Platform ? $"{name}Platform" : name
            : throw new ArgumentOutOfRangeException(nameof(databaseKey), databaseKey, "Unknown database key.");
}
