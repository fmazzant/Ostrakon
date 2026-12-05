using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Formatting;

/// <summary>
/// Writes an entry as a JSON object, with <see cref="Utf8JsonWriter"/> only: no reflection, so it works with
/// trimming and Native AOT. On a single line (JSON Lines, the default), or indented, one field per line and
/// an empty line after the object, to be read by a person.
/// </summary>
/// <example>
/// <code>
/// {"timestamp":"2026-12-05T12:45:01.1234567+00:00","level":"Information","category":"MyApp.Orders",
///  "message":"Order 42 created","template":"Order {OrderId} created","properties":{"OrderId":42}}
/// </code>
/// </example>
internal sealed class JsonLinesFormatter(bool indented = false) : IOstrakonFormatter
{
    private static readonly JsonWriterOptions s_lineOptions = new()
    {
        // Logs are not embedded in HTML: keep characters such as accents and quotes readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = false,
        SkipValidation = true,
    };

    private static readonly JsonWriterOptions s_indentedOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
        NewLine = "\n",   // the same line terminator the file target writes, on every system
        SkipValidation = true,
    };

    [ThreadStatic]
    private static ArrayBufferWriter<byte>? t_buffer;

    // One writer per layout: the options of a Utf8JsonWriter cannot change after it is created.
    [ThreadStatic]
    private static Utf8JsonWriter? t_lineJson;

    [ThreadStatic]
    private static Utf8JsonWriter? t_indentedJson;

    public void Format(LogEntry entry, TextWriter writer)
    {
        var buffer = t_buffer ??= new ArrayBufferWriter<byte>(1024);
        buffer.ResetWrittenCount();

        var json = indented ? t_indentedJson : t_lineJson;
        if (json is null)
        {
            json = new Utf8JsonWriter(buffer, indented ? s_indentedOptions : s_lineOptions);
            if (indented)
            {
                t_indentedJson = json;
            }
            else
            {
                t_lineJson = json;
            }
        }
        else
        {
            json.Reset(buffer);
        }

        WriteEntry(json, entry);
        json.Flush();

        var bytes = buffer.WrittenSpan;
        var chars = ArrayPool<char>.Shared.Rent(Encoding.UTF8.GetMaxCharCount(bytes.Length));
        try
        {
            var count = Encoding.UTF8.GetChars(bytes, chars);
            writer.Write(chars, 0, count);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(chars);
        }

        // Indented: an empty line after the object, so the entries stand apart; the caller ends the line.
        if (indented)
        {
            writer.Write('\n');
        }

        // Don't keep large buffers alive on pool threads after an unusually big entry.
        if (buffer.Capacity > 64 * 1024)
        {
            t_buffer = null;
            t_lineJson = null;
            t_indentedJson = null;
        }
    }

    private static void WriteEntry(Utf8JsonWriter json, LogEntry entry)
    {
        json.WriteStartObject();
        json.WriteString("timestamp", entry.Timestamp);
        json.WriteString("level", LevelName(entry.Level));
        json.WriteString("category", entry.Category);

        if (entry.EventId.Id != 0)
        {
            json.WriteNumber("eventId", entry.EventId.Id);
        }

        if (!string.IsNullOrEmpty(entry.EventId.Name))
        {
            json.WriteString("eventName", entry.EventId.Name);
        }

        json.WriteString("message", entry.Message);

        if (entry.Template is not null)
        {
            json.WriteString("template", entry.Template);
        }

        if (entry.Properties.Count > 0)
        {
            json.WriteStartObject("properties");
            foreach (var (name, value) in entry.Properties)
            {
                json.WritePropertyName(name);
                JsonValueWriter.Write(json, value);
            }

            json.WriteEndObject();
        }

        if (entry.Exception is not null)
        {
            json.WriteString("exception", entry.Exception);
        }

        if (entry.TraceId is not null)
        {
            json.WriteString("traceId", entry.TraceId);
        }

        if (entry.SpanId is not null)
        {
            json.WriteString("spanId", entry.SpanId);
        }

        json.WriteEndObject();
    }

    internal static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "Trace",
        LogLevel.Debug => "Debug",
        LogLevel.Information => "Information",
        LogLevel.Warning => "Warning",
        LogLevel.Error => "Error",
        LogLevel.Critical => "Critical",
        _ => "None",
    };
}
