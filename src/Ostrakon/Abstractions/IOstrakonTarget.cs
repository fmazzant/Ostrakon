namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// The write contract: the only thing a new destination has to implement.
/// </summary>
/// <remarks>
/// Batching, retries, the circuit breaker and the file fallback are handled by Ostrakon:
/// the target only writes. Calls are never concurrent for the same target instance.
/// A target that needs setup or cleanup can derive from <see cref="OstrakonTarget"/> instead.
/// </remarks>
public interface IOstrakonTarget
{
    /// <summary>Writes a batch of entries. Throw to signal a failure: the batch will be retried.</summary>
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}
