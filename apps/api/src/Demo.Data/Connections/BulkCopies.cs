using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Data.Connections;

/// <summary>Bulk copies over the connection of a context, so they have its login, tenant and transaction.</summary>
public static class BulkCopies
{
    /// <summary>A copy inside the context's open transaction, whose rows the database checks like any other.</summary>
    public static SqlBulkCopy In(DemoDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var transaction = db.Database.CurrentTransaction ?? throw new InvalidOperationException("A bulk copy needs an open transaction.");
        return new((SqlConnection)db.Database.GetDbConnection(), SqlBulkCopyOptions.CheckConstraints, (SqlTransaction)transaction.GetDbTransaction());
    }
}
