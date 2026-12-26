using System.Data.Common;

namespace Demo.Data.Connections;

/// <summary>The one place SQL connections come from, for EF and raw SQL alike.</summary>
public interface IDbConnectionFactory
{
    /// <summary>Returns an unopened connection to the database with this key, for EF Core to open. The caller owns it.</summary>
    DbConnection Create(string databaseKey, DatabaseLogin login = DatabaseLogin.App);

    /// <summary>The connection string of the database with this key, to point a connection there before it opens.</summary>
    string ConnectionString(string databaseKey, DatabaseLogin login = DatabaseLogin.App);

    /// <summary>
    /// Returns an unopened connection to <c>master</c> on the server that holds the database with this key, with the
    /// same credentials, for EF Core to create or drop that database. The caller owns it.
    /// </summary>
    DbConnection CreateMaster(string databaseKey);

    /// <summary>Returns an open connection to the database with this key, for raw SQL. The caller owns it.</summary>
    Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken, DatabaseLogin login = DatabaseLogin.App);
}
