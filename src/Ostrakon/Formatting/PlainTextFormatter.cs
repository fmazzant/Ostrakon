using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Formatting;

/// <summary>
/// <c>2026-12-05 13:45:01.123 +01:00 [INF] Category: message</c>, in local time,
/// followed by the exception on the next lines, if any.
/// </summary>
internal sealed class PlainTextFormatter : IOstrakonFormatter
{
    public void Format(LogEntry entry, TextWriter writer)
    {
        writer.Write(entry.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture));
        writer.Write(" [");
        writer.Write(ShortLevel(entry.Level));
        writer.Write("] ");
        writer.Write(entry.Category);
        writer.Write(": ");
        writer.Write(entry.Message);

        if (entry.Exception is not null)
        {
            writer.WriteLine();
            writer.Write(entry.Exception);
        }
    }

    private static string ShortLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "NON",
    };
}
