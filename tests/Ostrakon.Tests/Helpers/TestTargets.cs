namespace Ostrakon.Tests.Helpers;

/// <summary>Keeps every batch it receives.</summary>
internal class CollectingTarget : IOstrakonTarget
{
    private readonly Lock _lock = new();
    private readonly List<IReadOnlyList<LogEntry>> _batches = [];

    public IReadOnlyList<IReadOnlyList<LogEntry>> Batches
    {
        get
        {
            lock (_lock)
            {
                return _batches.ToList();
            }
        }
    }

    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_lock)
            {
                return _batches.SelectMany(b => b).ToList();
            }
        }
    }

    public virtual ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        lock (_lock)
        {
            _batches.Add(batch.ToList());
        }

        return default;
    }
}

/// <summary>Fails a given number of times, then writes.</summary>
internal sealed class FlakyTarget(int failures) : CollectingTarget
{
    private int _remainingFailures = failures;

    public int Attempts { get; private set; }

    public bool Succeed { get; set; }

    public override ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        Attempts++;
        if (!Succeed && _remainingFailures > 0)
        {
            _remainingFailures--;
            throw new IOException("Remote destination unavailable.");
        }

        return base.WriteAsync(batch, ct);
    }
}

/// <summary>Records the calls of the <see cref="OstrakonTarget"/> lifecycle.</summary>
internal sealed class LifecycleTarget : OstrakonTarget
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_calls)
            {
                return _calls.ToList();
            }
        }
    }

    public int Written { get; private set; }

    public override ValueTask InitializeAsync(CancellationToken ct) => Record("init");

    public override ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        Written += batch.Count;
        return Record("write");
    }

    public override ValueTask FlushAsync(CancellationToken ct) => Record("flush");

    public override ValueTask DisposeAsync() => Record("dispose");

    private ValueTask Record(string call)
    {
        lock (_calls)
        {
            _calls.Add(call);
        }

        return default;
    }
}
