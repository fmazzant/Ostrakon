using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// The in-memory queue between the calling threads and the dispatcher.
/// </summary>
/// <remarks>
/// When it fills up, Trace and Debug entries are dropped first (from 80% of the capacity),
/// then Information entries (at full capacity). Warning, Error and Critical entries are never dropped.
/// </remarks>
internal sealed class OstrakonQueue
{
    private readonly Channel<LogEntry> _channel = Channel.CreateUnbounded<LogEntry>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private readonly int _capacity;
    private readonly int _lowLevelLimit;
    private int _count;
    private long _dropped;

    public OstrakonQueue(int capacity)
    {
        _capacity = Math.Max(1, capacity);
        _lowLevelLimit = Math.Max(1, _capacity / 10 * 8);
    }

    public int Count => Volatile.Read(ref _count);

    /// <summary>True once the queue has been completed and every entry has been read.</summary>
    public bool IsCompleted => _channel.Reader.Completion.IsCompleted;

    /// <summary>
    /// Not an entry: the place in the queue where the targets change after a reload. Entries written before it go
    /// to the old targets, those after it to the new ones, whatever thread wrote them.
    /// </summary>
    public static LogEntry ChangeMarker { get; } = new(
        default, LogLevel.None, "", default, "", null, new Dictionary<string, object?>(), null, null, null);

    /// <summary>Writes the <see cref="ChangeMarker"/>; it never counts against the capacity.</summary>
    public bool TryEnqueueChangeMarker() => _channel.Writer.TryWrite(ChangeMarker);

    public bool TryEnqueue(LogEntry entry)
    {
        var count = Volatile.Read(ref _count);
        var drop = entry.Level switch
        {
            LogLevel.Trace or LogLevel.Debug => count >= _lowLevelLimit,
            LogLevel.Information => count >= _capacity,
            _ => false,
        };

        if (drop)
        {
            Interlocked.Increment(ref _dropped);
            return false;
        }

        if (!_channel.Writer.TryWrite(entry))
        {
            return false; // Completed: the application is shutting down.
        }

        Interlocked.Increment(ref _count);
        return true;
    }

    public bool TryRead(out LogEntry entry)
    {
        if (_channel.Reader.TryRead(out entry!))
        {
            if (!ReferenceEquals(entry, ChangeMarker))
            {
                Interlocked.Decrement(ref _count);
            }

            return true;
        }

        return false;
    }

    public ValueTask<bool> WaitToReadAsync(CancellationToken ct) => _channel.Reader.WaitToReadAsync(ct);

    public void Complete() => _channel.Writer.TryComplete();

    /// <summary>Returns the number of entries dropped since the last call.</summary>
    public long TakeDropped() => Interlocked.Exchange(ref _dropped, 0);
}
