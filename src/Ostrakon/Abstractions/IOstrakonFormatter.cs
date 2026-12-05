namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Turns a log entry into text. Used by text targets such as the file and console targets.
/// </summary>
/// <remarks>Implementations must be thread-safe. The caller writes the line terminator.</remarks>
public interface IOstrakonFormatter
{
    /// <summary>Writes <paramref name="entry"/> to <paramref name="writer"/>, without a trailing newline.</summary>
    void Format(LogEntry entry, TextWriter writer);
}
