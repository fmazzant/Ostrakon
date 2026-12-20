using System.Diagnostics;
using System.Threading.Channels;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Background loop that reads the queue, forms batches (by size or by time) and hands them to every target.
/// </summary>
/// <remarks>
/// The set of targets can change while it runs, after a reload of the configuration: the change is applied by the loop
/// itself when it reads the change marker in the queue, so every entry queued before the change goes to the old targets
/// and every entry queued after it to the new ones.
/// </remarks>
internal sealed class Dispatcher
{
    private readonly OstrakonQueue _queue;
    private readonly int _batchSize;
    private readonly TimeSpan _batchInterval;
    private readonly Channel<TaskCompletionSource> _flushRequests = Channel.CreateUnbounded<TaskCompletionSource>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Channel<RunnerChange> _changes = Channel.CreateUnbounded<RunnerChange>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly List<Task> _retired = [];

    private TargetRunner[] _runners;
    private Task _loop = Task.CompletedTask;

    public Dispatcher(OstrakonQueue queue, TargetRunner[] runners, int batchSize, TimeSpan batchInterval)
    {
        _queue = queue;
        _runners = runners;
        _batchSize = Math.Max(1, batchSize);
        _batchInterval = batchInterval > TimeSpan.Zero ? batchInterval : TimeSpan.FromMilliseconds(1);
    }

    /// <summary>Completes after the queue is completed and every target has written and been disposed.</summary>
    public Task Completion => _loop;

    public void Start() => _loop = Task.Run(RunAsync);

    /// <summary>Replaces the runners before the loop starts.</summary>
    public void SetRunners(TargetRunner[] runners) => _runners = runners;

    /// <summary>
    /// Replaces the runners while the loop runs, at the change marker it writes in the queue: the entries before it
    /// go to the current runners, then <paramref name="removed"/> write what they were given, flush and dispose their
    /// targets. Called under the pipeline's lock, so changes and markers are in the same order.
    /// </summary>
    public void ChangeRunners(TargetRunner[] runners, TargetRunner[] removed)
    {
        _changes.Writer.TryWrite(new RunnerChange(runners, removed));
        _queue.TryEnqueueChangeMarker();
    }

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
                    if (ReferenceEquals(entry, OstrakonQueue.ChangeMarker))
                    {
                        ApplyNextChange(batch);
                        continue;
                    }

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
            if (ReferenceEquals(entry, OstrakonQueue.ChangeMarker))
            {
                ApplyNextChange(batch);
                continue;
            }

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

    /// <summary>At a change marker: the batch formed so far goes to the current runners, then the next change applies.</summary>
    private void ApplyNextChange(List<LogEntry> batch)
    {
        if (batch.Count > 0)
        {
            Dispatch(batch);
        }

        if (_changes.Reader.TryRead(out var change))
        {
            Apply(change);
        }
    }

    private void Apply(RunnerChange change)
    {
        _runners = change.Runners;
        foreach (var runner in change.Removed)
        {
            runner.Complete();
            _retired.Add(runner.Completion);
        }

        _retired.RemoveAll(static t => t.IsCompleted);
    }

    private void CompleteWhenFlushed(TaskCompletionSource flush)
    {
        if (_runners.Length == 0)
        {
            flush.TrySetResult();
            return;
        }

        var flushes = new Task[_runners.Length];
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

        // The targets removed by a reload that are still writing.
        await Task.WhenAll(_retired).ConfigureAwait(false);
    }

    private readonly record struct RunnerChange(TargetRunner[] Runners, TargetRunner[] Removed);
}
