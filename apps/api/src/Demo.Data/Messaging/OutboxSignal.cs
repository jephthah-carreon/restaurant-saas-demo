using System.Data.Common;
using Demo.Platform.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Demo.Data.Messaging;

/// <summary>Wakes the dispatcher when a save commits new outbox messages, so they go out at once rather than at the next poll.</summary>
public sealed class OutboxSignal : IDisposable
{
    private readonly SemaphoreSlim _pending = new(0, 1);

    public void Notify()
    {
        try
        {
            _pending.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already signalled; one wake-up covers every message saved since.
        }
    }

    /// <summary>Waits for a signal or <paramref name="timeout"/>, whichever comes first; true when signalled.</summary>
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _pending.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _pending.Dispose();
}

/// <summary>
/// Signals the dispatcher after a save that added outbox messages has committed. It must be registered after
/// <see cref="Interceptors.AuditChainInterceptor"/>, whose own transaction is committed by then; a save inside a caller's
/// transaction signals when the caller commits.
/// </summary>
public sealed class OutboxSignalInterceptor(OutboxSignal signal) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private bool _added;
    private bool _awaitsCommit;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        _added = HasNew(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _added = HasNew(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Signal(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Signal(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Committed();

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Committed();
        return Task.CompletedTask;
    }

    private static bool HasNew(DbContext? context) =>
        context?.ChangeTracker.Entries<OutboxMessage>().Any(entry => entry.State == EntityState.Added) == true;

    private void Signal(DbContext? context)
    {
        if (_added && context?.Database.CurrentTransaction is null)
        {
            signal.Notify();
        }
        else if (_added)
        {
            _awaitsCommit = true;
        }

        _added = false;
    }

    private void Committed()
    {
        if (_awaitsCommit)
        {
            signal.Notify();
        }

        _awaitsCommit = false;
    }
}
