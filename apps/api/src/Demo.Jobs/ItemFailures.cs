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

    public void ThrowIfAny()
    {
        if (_first is not null)
        {
            throw new InvalidOperationException($"{what}: {_count} failed.", _first);
        }
    }
}
