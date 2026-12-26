namespace Demo.Data.Locking;

/// <summary>
/// An exclusive, named lock shared by every process that uses the same database. A holder isn't told when it loses the
/// lock with its connection, so run one worker per database.
/// </summary>
public interface IAppLock
{
    /// <summary>
    /// Takes the lock without waiting. Returns a handle that releases it when disposed, or <see langword="null"/>
    /// when another holder has it.
    /// </summary>
    Task<IAsyncDisposable?> TryAcquireAsync(string resource, CancellationToken cancellationToken);
}
