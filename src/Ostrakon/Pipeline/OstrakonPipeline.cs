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
    private readonly IServiceProvider _services;
    private readonly FallbackWriter _fallback;
    private readonly OstrakonQueue _queue;
    private readonly TargetRunner[] _fixed;
    private readonly Dispatcher _dispatcher;
    private readonly Lock _stateLock = new();
    private readonly List<TargetRunner> _retiredRunners = [];
    private ConfiguredRunners[] _configured;
    private TargetRunner[] _runners;
    private int _nextIndex;
    private volatile bool _hasTargets;
    private volatile bool _started;
    private bool _disposed;

    /// <param name="options">The pipeline settings.</param>
    /// <param name="targets">The targets of the code: they never change.</param>
    /// <param name="configured">The targets of <c>Logging:Ostrakon</c>, by key: <see cref="Reconfigure"/> replaces them.</param>
    /// <param name="services">The services the target factories use.</param>
    public OstrakonPipeline(
        OstrakonOptions options,
        IReadOnlyList<TargetRegistration> targets,
        IReadOnlyList<ConfiguredTargets> configured,
        IServiceProvider services)
    {
        _options = options;
        _services = services;

        var fallbackDirectory = OstrakonPaths.Resolve(options.FallbackPath);
        SelfLog.Directory = fallbackDirectory;
        _fallback = new FallbackWriter(fallbackDirectory);

        _queue = new OstrakonQueue(options.QueueCapacity);
        _fixed = targets.Select(CreateRunner).ToArray();
        _configured = configured.Select(c => new ConfiguredRunners(c.Signature, c.Registrations.Select(CreateRunner).ToArray())).ToArray();
        _runners = AllRunners();
        _hasTargets = _runners.Length > 0;
        _dispatcher = new Dispatcher(_queue, _runners, options.BatchSize, options.BatchInterval);
    }

    public OstrakonPipeline(OstrakonOptions options, IReadOnlyList<TargetRegistration> targets, IServiceProvider services)
        : this(options, targets, [], services)
    {
    }

    /// <summary>The signatures of the configured targets in use, for the tests.</summary>
    internal IReadOnlyList<string> ConfiguredSignatures
    {
        get
        {
            lock (_stateLock)
            {
                return _configured.Select(c => c.Signature).ToArray();
            }
        }
    }

    public void Enqueue(LogEntry entry)
    {
        if (!_hasTargets)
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

    /// <summary>
    /// Applies a new reading of <c>Logging:Ostrakon</c>: the keys whose settings did not change keep their targets;
    /// the targets of the keys removed or changed write what they were given, flush and are disposed; the new ones start
    /// after them. Entries logged before the change go to the old targets, those after it to the new ones.
    /// </summary>
    public void Reconfigure(IReadOnlyList<ConfiguredTargets> configured)
    {
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            var current = _configured.ToDictionary(static c => c.Signature, StringComparer.Ordinal);
            var next = new ConfiguredRunners[configured.Count];
            var added = new List<TargetRunner>();
            for (var i = 0; i < configured.Count; i++)
            {
                if (current.Remove(configured[i].Signature, out var kept))
                {
                    next[i] = kept;
                    continue;
                }

                var runners = configured[i].Registrations.Select(CreateRunner).ToArray();
                next[i] = new ConfiguredRunners(configured[i].Signature, runners);
                added.AddRange(runners);
            }

            var removed = current.Values.SelectMany(static c => c.Runners).ToArray();
            if (added.Count == 0 && removed.Length == 0)
            {
                return;
            }

            _configured = next;
            _runners = AllRunners();
            _retiredRunners.RemoveAll(static r => r.Completion.IsCompleted);
            _hasTargets = _runners.Length > 0;

            if (!_started)
            {
                // Nothing was created yet: the new set simply takes the place of the old one.
                _dispatcher.SetRunners(_runners);
                return;
            }

            // Created here, on the thread of the reload, while the services are certainly alive.
            var previous = Task.WhenAll(removed.Select(static r => r.Completion));
            foreach (var runner in added)
            {
                runner.EnsureCreated();
                runner.Start(after: previous);
            }

            _retiredRunners.AddRange(removed);
            _dispatcher.ChangeRunners(_runners, removed);
        }
    }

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
            foreach (var runner in _runners.Concat(_retiredRunners))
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

    private TargetRunner CreateRunner(TargetRegistration registration)
        => new(registration, _nextIndex++, _services, _options, _fallback);

    private TargetRunner[] AllRunners() => [.. _fixed, .. _configured.SelectMany(static c => c.Runners)];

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

    /// <summary>The runners of one key of <c>Logging:Ostrakon</c>.</summary>
    private sealed record ConfiguredRunners(string Signature, TargetRunner[] Runners);
}
