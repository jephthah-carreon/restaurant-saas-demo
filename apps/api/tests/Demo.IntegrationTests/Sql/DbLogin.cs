namespace Demo.IntegrationTests.Sql;

/// <summary>The four logins <c>db/provision.sql</c> creates, as the app's hosts and the migration bundle use them.</summary>
public enum DbLogin
{
    TenantApi,
    PlatformApi,
    Jobs,
    Migrator,
}
