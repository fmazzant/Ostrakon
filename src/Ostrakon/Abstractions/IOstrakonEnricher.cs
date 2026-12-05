namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Adds information to every log entry, e.g. a tenant id read from the current request.
/// </summary>
/// <remarks>
/// Enrichers run on the calling thread, so they must be fast and thread-safe.
/// Exceptions they throw are caught and reported to the self-log.
/// </remarks>
public interface IOstrakonEnricher
{
    /// <summary>Adds properties to the entry, typically with <see cref="LogEntryBuilder.Add"/>.</summary>
    void Enrich(LogEntryBuilder entry);
}
