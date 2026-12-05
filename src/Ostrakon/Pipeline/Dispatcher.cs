using System.Diagnostics;
using System.Threading.Channels;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Background loop that reads the queue, forms batches (by size or by time) and hands them to every target.
/// </summary>
internal sealed class Dispatcher
{
    private readonly OstrakonQueue _queue;
    private readonly IReadOnlyList<TargetRunner> _runners;
    private readonly int _batchSize;
    private readonly TimeSpan _batchInterval;
    private readonly Channel<TaskCompletionSource> _flushRequests = Channel.CreateUnbounded<TaskCompletionSource>(
        new UnboundedChannelOptions { SingleReader = true });

    private Task _loop = Task.CompletedTask;

    public Dispatcher(OstrakonQueue queue, IReadOnlyList<TargetRunner> runners, int batchSize, TimeSpan batchInterval)
    {
        _queue = queue;
        _runners = runners;
        _batchSize = Math.Max(1, batchSize);
        _batchInterval = batchInterval > TimeSpan.Zero ? batchInterval : TimeSpan.FromMilliseconds(1);
    }

    /// <summary>Completes after the queue is completed and every target has written and been disposed.</summary>
    public Task Completion => _loop;

    public void Start() => _loop = Task.Run(RunAsync);

    /// <summary>Sends every pending entry and completes when the targets have written them.</summary>
    public Task FlushAsync()
    {
        var request = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _flushRequests.Writer.TryWrite(request) ? request.Task : Task.CompletedTask;
    }

    private async Task RunAsync()
    {
        OstrakonContext.MarkInternal();

        var batch = new List<LogEntry>(_batchSize);
        var firstEntryTime = 0L;

        while (true)
        {
            try
            {
                while (batch.Count < _batchSize && _queue.TryRead(out var entry))
                {
                    if (batch.Count == 0)
                    {
                        firstEntryTime = Stopwatch.GetTimestamp();
                    }

                    batch.Add(entry);
                }

                if (batch.Count >= _batchSize)
                {
                    Dispatch(batch);
                    continue;
                }

                if (_flushRequests.Reader.TryRead(out var flush))
                {
                    DrainQueue(batch);
                    CompleteWhenFlushed(flush);
                    continue;
                }

                if (_queue.IsCompleted)
                {
                    DrainQueue(batch);
                    await CompleteRunnersAsync().ConfigureAwait(false);
                    while (_flushRequests.Reader.TryRead(out var pending))
                    {
                        pending.TrySetResult();
                    }

                    return;
                }

                var wait = Timeout.InfiniteTimeSpan;
                if (batch.Count > 0)
                {
                    wait = _batchInterval - Stopwatch.GetElapsedTime(firstEntryTime);
                    if (wait <= TimeSpan.Zero)
                    {
                        Dispatch(batch);
                        continue;
                    }
                }

                await WaitAsync(wait).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // The loop must never die: a dead dispatcher would silently stop all logging.
                SelfLog.Write("Unexpected error in the dispatcher.", ex);
            }
        }
    }

    /// <summary>Waits until an entry or a flush request arrives, or until <paramref name="timeout"/> elapses.</summary>
    private async Task WaitAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource();
        if (timeout != Timeout.InfiniteTimeSpan)
        {
            cts.CancelAfter(timeout);
        }

        var entries = _queue.WaitToReadAsync(cts.Token).AsTask();
        var flushes = _flushRequests.Reader.WaitToReadAsync(cts.Token).AsTask();
        await Task.WhenAny(entries, flushes).ConfigureAwait(false);
        cts.Cancel();
    }

    private void DrainQueue(List<LogEntry> batch)
    {
        while (_queue.TryRead(out var entry))
        {
            batch.Add(entry);
            if (batch.Count >= _batchSize)
            {
                Dispatch(batch);
            }
        }

        if (batch.Count > 0)
        {
            Dispatch(batch);
        }
    }

    private void Dispatch(List<LogEntry> batch)
    {
        var entries = batch.ToArray();
        batch.Clear();

        foreach (var runner in _runners)
        {
            runner.Post(entries);
        }

        var dropped = _queue.TakeDropped();
        if (dropped > 0)
        {
            SelfLog.Write($"The queue was full: {dropped} low-level entries were dropped.");
        }
    }

    private void CompleteWhenFlushed(TaskCompletionSource flush)
    {
        if (_runners.Count == 0)
        {
            flush.TrySetResult();
            return;
        }

        var flushes = new Task[_runners.Count];
        for (var i = 0; i < flushes.Length; i++)
        {
            flushes[i] = _runners[i].FlushAsync();
        }

        // Not awaited: the dispatcher keeps reading the queue while the targets flush.
        Task.WhenAll(flushes).ContinueWith(
            static (_, state) => ((TaskCompletionSource)state!).TrySetResult(),
            flush,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task CompleteRunnersAsync()
    {
        foreach (var runner in _runners)
        {
            runner.Complete();
        }

        foreach (var runner in _runners)
        {
            await runner.Completion.ConfigureAwait(false);
        }
    }
}
