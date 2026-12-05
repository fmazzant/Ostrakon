using Mafesoft.Logging.Ostrakon.Formatting;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>The built-in formatters.</summary>
public static class OstrakonFormatters
{
    /// <summary>One JSON object per line (JSON Lines). The default for files.</summary>
    public static IOstrakonFormatter JsonLines { get; } = new JsonLinesFormatter();

    /// <summary>
    /// The same JSON object as <see cref="JsonLines"/>, indented, one field per line, with an empty line after it:
    /// to be read by a person. A file written with it is not JSON Lines: tools that read one line at a time do not
    /// understand it; <c>jq</c> does. The file target gives it the <c>.json</c> extension.
    /// </summary>
    public static IOstrakonFormatter JsonIndented { get; } = new JsonLinesFormatter(indented: true);

    /// <summary>
    /// A readable single line: <c>2026-12-05 13:45:01.123 +01:00 [INF] Category: message</c>,
    /// followed by the exception, if any. The default for the console.
    /// </summary>
    public static IOstrakonFormatter PlainText { get; } = new PlainTextFormatter();
}
