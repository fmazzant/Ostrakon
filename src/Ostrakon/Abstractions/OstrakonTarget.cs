namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Optional base class for targets that need initialization (e.g. creating a table),
/// a final flush or cleanup.
/// </summary>
public abstract class OstrakonTarget : IOstrakonTarget, IAsyncDisposable
{
    /// <summary>
    /// Called once, before the first write. If it throws, it is called again before the next write.
    /// </summary>
    public virtual ValueTask InitializeAsync(CancellationToken ct) => default;

    /// <inheritdoc />
    public abstract ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);

    /// <summary>Called when the application flushes the logs, typically at shutdown.</summary>
    public virtual ValueTask FlushAsync(CancellationToken ct) => default;

    /// <summary>Releases the target's resources. Called once, after the last flush.</summary>
    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return default;
    }
}
