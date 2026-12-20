using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Wraps one target with its own buffer, retries with exponential backoff, a circuit breaker
/// and the file fallback. Targets are isolated: when one fails, the others keep writing.
/// </summary>
internal sealed class TargetRunner
{
    private readonly TargetRegistration _registration;
    private readonly int _index;
    private readonly IServiceProvider _services;
    private readonly OstrakonOptions _options;
    private readonly FallbackWriter _fallback;
    private readonly Channel<Work> _work;
    private readonly CancellationTokenSource _shutdown = new();

    private IOstrakonTarget? _target;
    private bool _initialized;
    private int _consecutiveFailures;
    private long _circuitOpenUntil;
    private Task _loop = Task.CompletedTask;

    public TargetRunner(
        TargetRegistration registration,
        int index,
        IServiceProvider services,
        OstrakonOptions options,
        FallbackWriter fallback)
    {
        _registration = registration;
        _index = index;
        _services = services;
        _options = options;
        _fallback = fallback;
        _work = Channel.CreateBounded<Work>(new BoundedChannelOptions(Math.Max(1, options.TargetBufferCapacity))
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    /// <summary>The target's type name, used for the fallback file and the self-log.</summary>
    public string Name => _target?.GetType().Name ?? $"target{_index}";

    public Task Completion => _loop;

    /// <summary>Starts writing; after <paramref name="after"/> completes, if given.</summary>
    /// <param name="after">
    /// The targets this one replaces after a reload: they finish writing what they were given before this one starts,
    /// so two file targets never write the same file at once. Meanwhile its batches wait in its buffer.
    /// </param>
    public void Start(Task? after = null) => _loop = Task.Run(() => RunAsync(after));

    /// <summary>
    /// Creates the target on the calling thread, before the pipeline starts. The factory resolves
    /// services, and that must happen while the service provider is certainly still alive.
    /// Initialization, which may do I/O, stays on the background flow.
    /// </summary>
    public void EnsureCreated()
    {
        if (_target is not null)
        {
            return;
        }

        try
        {
            _target = _registration.Factory(_services)
                ?? throw new InvalidOperationException("The target factory returned null.");
        }
        catch (Exception ex)
        {
            SelfLog.Write($"Target '{Name}' could not be created; it will be retried at the first write.", ex);
        }
    }

    /// <summary>Queues a batch without blocking. If the buffer is full, the batch goes to the fallback file.</summary>
    public void Post(LogEntry[] batch)
    {
        if (!_work.Writer.TryWrite(new Work(batch, null)))
        {
            SelfLog.Write($"The buffer of target '{Name}' is full: a batch of {batch.Length} entries was written to the fallback file.");
            _fallback.Write(Name, Filter(batch));
        }
    }

    /// <summary>Completes once the batches queued so far are written and the target has flushed.</summary>
    public Task FlushAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _work.Writer.TryWrite(new Work(null, done)) ? done.Task : FlushSlowAsync(done);
    }

    /// <summary>No more batches will arrive: write what is left, flush and dispose the target.</summary>
    public void Complete() => _work.Writer.TryComplete();

    /// <summary>Shutdown is out of time: stop retrying and send what is left to the fallback file.</summary>
    public void Cancel() => _shutdown.Cancel();

    private async Task FlushSlowAsync(TaskCompletionSource done)
    {
        try
        {
            await _work.Writer.WriteAsync(new Work(null, done)).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            return;
        }

        await done.Task.ConfigureAwait(false);
    }

    private async Task RunAsync(Task? after)
    {
        OstrakonContext.MarkInternal();

        if (after is not null)
        {
            try
            {
                await after.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The runners it replaces never throw; whatever happened there, this one writes.
            }
        }

        // Initialize right away rather than at the first write, so setup errors show up early.
        if (_target is not null)
        {
            try
            {
                await GetTargetAsync(_shutdown.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Target '{Name}' could not be initialized; it will be retried at the first write.", ex);
            }
        }

        await foreach (var work in _work.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                if (work.Flushed is not null)
                {
                    await FlushTargetAsync().ConfigureAwait(false);
                    work.Flushed.TrySetResult();
                    continue;
                }

                var batch = Filter(work.Batch!);
                if (batch.Count > 0)
                {
                    await WriteAsync(batch).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Unexpected error in the runner of target '{Name}'.", ex);
                work.Flushed?.TrySetResult();
            }
        }

        await FlushTargetAsync().ConfigureAwait(false);
        await DisposeTargetAsync().ConfigureAwait(false);
    }

    private IReadOnlyList<LogEntry> Filter(LogEntry[] batch)
    {
        var minLevel = _registration.MinLevel;
        if (minLevel <= LogLevel.Trace)
        {
            return batch;
        }

        var filtered = new List<LogEntry>(batch.Length);
        foreach (var entry in batch)
        {
            if (entry.Level >= minLevel && entry.Level != LogLevel.None)
            {
                filtered.Add(entry);
            }
        }

        return filtered;
    }

    private async Task WriteAsync(IReadOnlyList<LogEntry> batch)
    {
        if (IsCircuitOpen())
        {
            _fallback.Write(Name, batch);
            return;
        }

        // After the circuit has been open, a single attempt decides whether it closes again.
        var halfOpen = _consecutiveFailures >= _options.CircuitBreakerThreshold;
        var ct = _shutdown.Token;

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var target = await GetTargetAsync(ct).ConfigureAwait(false);
                await target.WriteAsync(batch, ct).ConfigureAwait(false);
                _consecutiveFailures = 0;
                _circuitOpenUntil = 0;
                return;
            }
            catch (Exception ex)
            {
                if (halfOpen || attempt >= _options.RetryAttempts || ct.IsCancellationRequested)
                {
                    OnBatchFailed(batch, ex);
                    return;
                }
            }

            try
            {
                await Task.Delay(Backoff(attempt), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Shutting down: the next attempt fails fast and the batch goes to the fallback file.
            }
        }
    }

    private void OnBatchFailed(IReadOnlyList<LogEntry> batch, Exception ex)
    {
        _consecutiveFailures++;
        SelfLog.Write($"Target '{Name}' could not write a batch of {batch.Count} entries; it was written to the fallback file.", ex);

        if (_consecutiveFailures >= _options.CircuitBreakerThreshold)
        {
            _circuitOpenUntil = Stopwatch.GetTimestamp() + (long)(_options.CircuitBreakerDuration.TotalSeconds * Stopwatch.Frequency);
            SelfLog.Write($"Circuit of target '{Name}' opened for {_options.CircuitBreakerDuration.TotalSeconds:0} s after {_consecutiveFailures} failed batches.");
        }

        _fallback.Write(Name, batch);
    }

    private bool IsCircuitOpen() => _circuitOpenUntil != 0 && Stopwatch.GetTimestamp() < _circuitOpenUntil;

    private TimeSpan Backoff(int attempt)
    {
        var delay = _options.RetryBaseDelay * Math.Pow(2, attempt);
        return delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 100));
    }

    private async ValueTask<IOstrakonTarget> GetTargetAsync(CancellationToken ct)
    {
        // Normally created by EnsureCreated; this retries a factory that failed there.
        _target ??= _registration.Factory(_services)
            ?? throw new InvalidOperationException("The target factory returned null.");

        if (!_initialized)
        {
            if (_target is OstrakonTarget withSetup)
            {
                await withSetup.InitializeAsync(ct).ConfigureAwait(false);
            }

            _initialized = true;
        }

        return _target;
    }

    private async Task FlushTargetAsync()
    {
        if (_target is OstrakonTarget withFlush && _initialized)
        {
            try
            {
                await withFlush.FlushAsync(_shutdown.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Target '{Name}' failed to flush.", ex);
            }
        }
    }

    private async Task DisposeTargetAsync()
    {
        try
        {
            switch (_target)
            {
                case IAsyncDisposable asyncDisposable:
                    await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                    break;
                case IDisposable disposable:
                    disposable.Dispose();
                    break;
            }
        }
        catch (Exception ex)
        {
            SelfLog.Write($"Target '{Name}' failed to dispose.", ex);
        }

        // _shutdown is not disposed: Cancel() may still be called after the loop ends, and it holds no timer.
    }

    /// <summary>Either a batch to write or a flush request.</summary>
    private readonly record struct Work(LogEntry[]? Batch, TaskCompletionSource? Flushed);
}
