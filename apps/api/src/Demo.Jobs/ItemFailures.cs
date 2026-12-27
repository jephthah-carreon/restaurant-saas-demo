using Microsoft.Data.SqlClient;

namespace Demo.Jobs;

/// <summary>What a run couldn't do. It goes on past each, then counts as failed, so the health page shows it.</summary>
internal sealed class ItemFailures(string what)
{
    private Exception? _first;
    private int _count;

    public void Add(Exception exception)
    {
        _first ??= exception;
        _count++;
    }

    // SQL Server's own messages can quote the values of a row, so its number has to do.
    private static string Describe(Exception exception)
    {
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is SqlException sql)
            {
                return $"{exception.GetType().Name}: SQL Server error {sql.Number}.";
            }
        }

        return $"{exception.GetType().Name}: {exception.Message}";
    }

    public void ThrowIfAny()
    {
        if (_first is not null)
        {
            throw new InvalidOperationException($"{what}: {_count} failed, the first with {Describe(_first)}", _first);
        }
    }
}
