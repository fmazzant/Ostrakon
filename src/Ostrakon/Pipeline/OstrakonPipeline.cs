namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Owns the queue, the dispatcher and one runner per target, and coordinates start, flush and shutdown.
/// </summary>
/// <remarks>
/// The pipeline starts with the first log entry, not in the provider's constructor: the provider is
/// built while the logger factory is being resolved, and target factories may need services that
/// depend on it (such as <c>HttpClient</c>). At the first entry the logger factory exists and the
/// service provider is certainly still alive, even in an application that logs once and exits.
/// </remarks>
internal sealed class OstrakonPipeline : IDisposable, IAsyncDisposable
{
    [ThreadStatic]
    private static bool t_starting;

    private readonly OstrakonOptions _options;
    private readonly OstrakonQueue _queue;
    private readonly TargetRunner[] _runners;
    private readonly Dispatcher _dispatcher;
    private readonly Lock _stateLock = new();
    private volatile bool _started;
    private bool _disposed;

    public OstrakonPipeline(OstrakonOptions options, IReadOnlyList<TargetRegistration> targets, IServiceProvider services)
    {
        _options = options;

        var fallbackDirectory = OstrakonPaths.Resolve(options.FallbackPath);
        SelfLog.Directory = fallbackDirectory;
        var fallback = new FallbackWriter(fallbackDirectory);

        _queue = new OstrakonQueue(options.QueueCapacity);
        _runners = new TargetRunner[targets.Count];
        for (var i = 0; i < targets.Count; i++)
        {
            _runners[i] = new TargetRunner(targets[i], i, services, options, fallback);
        }

        _dispatcher = new Dispatcher(_queue, _runners, options.BatchSize, options.BatchInterval);
    }

    public void Enqueue(LogEntry entry)
    {
        if (_runners.Length == 0)
        {
            return;
        }

        if (!_started)
        {
            Start();
        }

        _queue.TryEnqueue(entry);
    }

    public Task FlushAsync(CancellationToken ct)
        => _started ? FlushStartedAsync(ct) : Task.CompletedTask;

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        bool started;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            started = _started;
        }

        // The dispatcher drains the queue, then the runners write, flush and dispose their targets.
        _queue.Complete();
        if (!started)
        {
            return;
        }

        var completion = _dispatcher.Completion;
        if (!await CompletesWithinAsync(completion, _options.ShutdownTimeout).ConfigureAwait(false))
        {
            // Out of time: stop retries, so the remaining batches go quickly to the fallback file.
            foreach (var runner in _runners)
            {
                runner.Cancel();
            }

            if (!await CompletesWithinAsync(completion, TimeSpan.FromSeconds(1)).ConfigureAwait(false))
            {
                SelfLog.Write($"Shutdown timed out after {_options.ShutdownTimeout.TotalSeconds:0} s; some entries may not have been written.");
            }
        }
    }

    private void Start()
    {
        // A target factory that logs while it runs: its entries just wait in the queue.
        if (t_starting)
        {
            return;
        }

        lock (_stateLock)
        {
            if (_started || _disposed)
            {
                return;
            }

            t_starting = true;
            try
            {
                foreach (var runner in _runners)
                {
                    runner.EnsureCreated();
                }

                foreach (var runner in _runners)
                {
                    runner.Start();
                }

                _dispatcher.Start();
                _started = true;
            }
            finally
            {
                t_starting = false;
            }
        }
    }

    private async Task FlushStartedAsync(CancellationToken ct)
    {
        try
        {
            await _dispatcher.FlushAsync().WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Out of time: what is still pending is written in the background or at shutdown.
        }
    }

    private static async Task<bool> CompletesWithinAsync(Task task, TimeSpan timeout)
    {
        try
        {
            await task.WaitAsync(timeout).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (Exception ex)
        {
            SelfLog.Write("Error while shutting down.", ex);
            return true;
        }
    }
}
