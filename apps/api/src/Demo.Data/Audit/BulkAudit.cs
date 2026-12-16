using Demo.Platform.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Demo.Data.Audit;

/// <summary>
/// The only way to change rows in bulk (D5.3 (3)): <c>ExecuteUpdate</c>, <c>ExecuteDelete</c> and raw SQL skip the
/// audit interceptor, so each runs here with one summary entry, naming the rows it touched, in the same transaction.
/// An architecture test fails the build on bulk writes anywhere else. The summary is saved with the scope's other
/// pending changes.
/// </summary>
public sealed class BulkAudit(DemoDbContext db, IAuditWriter audit)
{
    /// <summary>
    /// Runs <c>ExecuteUpdate</c> on <paramref name="rows"/>, then saves the summary with any other pending changes of this scope, all in one transaction. Returns the
    /// rows touched; nothing is kept if the summary can't be written.
    /// </summary>
    public Task<int> ExecuteUpdateAsync<T>(
        IQueryable<T> rows, Action<UpdateSettersBuilder<T>> setters, AuditIntent summary, CancellationToken cancellationToken) =>
        WrapAsync(token => rows.ExecuteUpdateAsync(setters, token), summary with { EntityType = summary.EntityType ?? typeof(T).Name }, cancellationToken);

    /// <summary>
    /// Runs <c>ExecuteDelete</c> on <paramref name="rows"/>, then saves the summary with any other pending changes of this scope, all in one transaction. Returns the
    /// rows touched; nothing is kept if the summary can't be written.
    /// </summary>
    public Task<int> ExecuteDeleteAsync<T>(IQueryable<T> rows, AuditIntent summary, CancellationToken cancellationToken) =>
        WrapAsync(rows.ExecuteDeleteAsync, summary with { EntityType = summary.EntityType ?? typeof(T).Name }, cancellationToken);

    /// <summary>
    /// Runs <paramref name="sql"/>, parameterised, then saves the summary with any other pending changes of this scope, all in one transaction. Returns the
    /// rows touched; nothing is kept if the summary can't be written.
    /// </summary>
    public Task<int> ExecuteSqlAsync(FormattableString sql, AuditIntent summary, CancellationToken cancellationToken) =>
        WrapAsync(token => db.Database.ExecuteSqlAsync(sql, token), summary, cancellationToken);

    private async Task<int> WrapAsync(Func<CancellationToken, Task<int>> write, AuditIntent summary, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var rows = await write(cancellationToken);
        await audit.WriteAsync(summary with { Details = new BulkDetails(rows, summary.Details) }, cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return rows;
    }

    private sealed record BulkDetails(int Rows, object? Details);
}
