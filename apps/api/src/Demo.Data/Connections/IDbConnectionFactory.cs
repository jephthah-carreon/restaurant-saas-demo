using System.Data.Common;

namespace Demo.Data.Connections;

/// <summary>The one place SQL connections come from, for EF and raw SQL alike.</summary>
public interface IDbConnectionFactory
{
    /// <summary>Returns an unopened connection to the database with this key, for EF Core to open. The caller owns it.</summary>
    DbConnection Create(string databaseKey);

    /// <summary>Returns an open connection to the database with this key, for raw SQL. The caller owns it.</summary>
    Task<DbConnection> OpenAsync(string databaseKey, CancellationToken cancellationToken);
}
