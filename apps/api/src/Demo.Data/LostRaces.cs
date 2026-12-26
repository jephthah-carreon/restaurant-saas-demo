using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data;

public static class LostRaces
{
    private const int Deadlock = 1205;

    /// <summary>Whether a row with the same unique key is already there, which another request may have just added.</summary>
    public static bool IsDuplicateKey(this DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.InnerException is SqlException { Number: 2601 or 2627 };
    }

    /// <summary>
    /// Whether something else changed the same rows at the same moment, so that nothing was saved and the work can be done
    /// again from a fresh read.
    /// </summary>
    public static bool IsLostRace(this Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        // EF wraps a deadlock once for the save and once more to suggest retries.
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is DbUpdateConcurrencyException or SqlException { Number: Deadlock })
            {
                return true;
            }
        }

        return false;
    }
}
