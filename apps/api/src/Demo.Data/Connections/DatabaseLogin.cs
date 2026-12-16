namespace Demo.Data.Connections;

/// <summary>Which database login a connection uses (D6.5).</summary>
public enum DatabaseLogin
{
    /// <summary>The process's own login: the tenant API, the jobs or the migrations login, as its host configures.</summary>
    App,

    /// <summary>The platform API login: reads across tenants, writes only to platform tables.</summary>
    Platform,
}

/// <summary>The login this scope's connections use; the admin host switches its requests to the platform login.</summary>
public sealed class DatabaseLoginContext
{
    public DatabaseLogin Login { get; private set; } = DatabaseLogin.App;

    public void UsePlatform() => Login = DatabaseLogin.Platform;
}
