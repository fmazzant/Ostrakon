namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Pipeline settings. The defaults are meant to suit most applications without being touched.
/// </summary>
public sealed class OstrakonOptions
{
    /// <summary>Maximum number of entries per batch. Default: 100.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>Maximum time an entry waits before its batch is sent. Default: 2 seconds.</summary>
    public TimeSpan BatchInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Capacity of the in-memory queue. Default: 10,000 entries.
    /// When the queue fills up, Trace and Debug entries are dropped first, then Information;
    /// Warning, Error and Critical entries are never dropped.
    /// </summary>
    public int QueueCapacity { get; set; } = 10_000;

    /// <summary>
    /// Number of batches each target can hold while it is busy. Default: 100.
    /// When a target's buffer is full, new batches go to the fallback file.
    /// </summary>
    public int TargetBufferCapacity { get; set; } = 100;

    /// <summary>Retries after a failed write, with exponential backoff. Default: 3.</summary>
    public int RetryAttempts { get; set; } = 3;

    /// <summary>Delay before the first retry; it doubles at each attempt. Default: 500 ms.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Consecutive failed batches that open a target's circuit breaker. Default: 5.</summary>
    public int CircuitBreakerThreshold { get; set; } = 5;

    /// <summary>How long an open circuit sends batches straight to the fallback file. Default: 30 seconds.</summary>
    public TimeSpan CircuitBreakerDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Folder for batches that could not be written, and for Ostrakon's own errors.
    /// Relative paths are resolved against the application's base directory. Default: <c>logs/fallback</c>.
    /// </summary>
    public string FallbackPath { get; set; } = Path.Combine("logs", "fallback");

    /// <summary>How long shutdown waits for pending entries to be written. Default: 5 seconds.</summary>
    public TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The wrappers of <see cref="OstrakonBuilder.WrapTargets"/>, applied to every target when it is created.</summary>
    internal List<Func<IOstrakonTarget, IServiceProvider, IOstrakonTarget>> TargetWrappers { get; } = [];
}
