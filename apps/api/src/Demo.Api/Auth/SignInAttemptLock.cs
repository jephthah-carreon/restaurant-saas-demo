namespace Demo.Api.Auth;

/// <summary>
/// Runs one sign-in attempt at a time per account, so each attempt reads the lockout state the previous one left and a
/// burst gets no more guesses checked than attempts made one by one. The password step takes its turn by email whether
/// or not an account has it, so queueing doesn't tell which emails have accounts. In memory: the API runs as one
/// instance (D11.1).
/// </summary>
internal sealed class SignInAttemptLock
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>The turn for a password attempt, by Identity's normalised email.</summary>
    public static string ForEmail(string normalizedEmail) => "email:" + normalizedEmail;

    /// <summary>The turn for a platform staff password attempt: platform and tenant accounts with one email are different accounts.</summary>
    public static string ForPlatformEmail(string normalizedEmail) => "platform-email:" + normalizedEmail;

    /// <summary>
    /// The turn for an account: the second step takes it, and the password step takes it inside its email turn once the
    /// email has an account (always email, then account, so the two can't deadlock).
    /// </summary>
    public static string ForUser(Guid userId) => "user:" + userId.ToString("N");

    /// <summary>The turn for a change to a platform staff account, so two people can't suspend each other at once.</summary>
    public const string StaffChange = "staff-change";

    /// <summary>Waits for the key's turn; disposing the result lets the next attempt in.</summary>
    public async Task<IDisposable> AcquireAsync(string key, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (_entries)
        {
            if (!_entries.TryGetValue(key, out entry!))
            {
                entry = new Entry();
                _entries[key] = entry;
            }

            entry.Users++;
        }

        try
        {
            await entry.Gate.WaitAsync(cancellationToken);
        }
        catch
        {
            Leave(key, entry);
            throw;
        }

        return new Turn(this, key, entry);
    }

    private void Leave(string key, Entry entry)
    {
        lock (_entries)
        {
            if (--entry.Users == 0)
            {
                _entries.Remove(key);
                entry.Gate.Dispose();
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public int Users { get; set; }
    }

    private sealed class Turn(SignInAttemptLock owner, string key, Entry entry) : IDisposable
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
            owner.Leave(key, entry);
        }
    }
}
