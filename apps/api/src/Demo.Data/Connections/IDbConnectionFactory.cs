using System.Data.Common;

namespace Demo.Data.Connections;

/// <summary>The one place SQL connections come from, for EF and raw SQL alike.</summary>
public interface IDbConnectionFactory
{
    /// <summary>Returns an unopened connection to the database with this key. The caller owns it.</summary>
    DbConnection Create(string databaseKey);
}
