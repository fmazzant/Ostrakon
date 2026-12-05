using Mafesoft.Logging.Ostrakon.Formatting;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>The built-in formatters.</summary>
public static class OstrakonFormatters
{
    /// <summary>One JSON object per line (JSON Lines). The default for files.</summary>
    public static IOstrakonFormatter JsonLines { get; } = new JsonLinesFormatter();

    /// <summary>
    /// A readable single line: <c>2026-12-05 13:45:01.123 +01:00 [INF] Category: message</c>,
    /// followed by the exception, if any. The default for the console.
    /// </summary>
    public static IOstrakonFormatter PlainText { get; } = new PlainTextFormatter();
}
