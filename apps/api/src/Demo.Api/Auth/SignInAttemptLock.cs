namespace Demo.Api.Auth;

/// <summary>
/// Runs one sign-in attempt at a time per account, so each attempt reads the lockout state the previous one left and a
/// burst gets no more guesses checked than attempts made one by one. In memory: the API runs as one instance (D11.1).
/// </summary>
internal sealed class SignInAttemptLock
{
    private readonly Dictionary<Guid, Entry> _entries = [];

    /// <summary>Waits for the account's turn; disposing the result lets the next attempt in.</summary>
    public async Task<IDisposable> AcquireAsync(Guid userId, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (_entries)
        {
            if (!_entries.TryGetValue(userId, out entry!))
            {
                entry = new Entry();
                _entries[userId] = entry;
            }

            entry.Users++;
        }

        try
        {
            await entry.Gate.WaitAsync(cancellationToken);
        }
        catch
        {
            Leave(userId, entry);
            throw;
        }

        return new Turn(this, userId, entry);
    }

    private void Leave(Guid userId, Entry entry)
    {
        lock (_entries)
        {
            if (--entry.Users == 0)
            {
                _entries.Remove(userId);
                entry.Gate.Dispose();
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public int Users { get; set; }
    }

    private sealed class Turn(SignInAttemptLock owner, Guid userId, Entry entry) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            entry.Gate.Release();
            owner.Leave(userId, entry);
        }
    }
}
