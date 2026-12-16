using Microsoft.EntityFrameworkCore;

namespace Demo.ArchitectureTests.Fixtures;

/// <summary>Bulk writes outside <c>BulkAudit</c>, for the bulk-write rule to find.</summary>
internal static class BulkWriteBypasses
{
    public static Task<int> Delete<T>(IQueryable<T> rows) => rows.ExecuteDeleteAsync();

    public static Func<IQueryable<T>, Task<int>> UpdateInALambda<T>()
        where T : class => rows => rows.ExecuteUpdateAsync(setters => setters.SetProperty(row => row, row => row));

    public static Task<int> RawSql(DbContext db) => db.Database.ExecuteSqlRawAsync("DELETE FROM app.Store");
}
