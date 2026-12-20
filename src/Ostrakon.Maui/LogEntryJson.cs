using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Maui;

/// <summary>
/// Writes an entry as the JSON line of <see cref="OstrakonFormatters.JsonLines"/> and reads it back, with
/// <see cref="Utf8JsonReader"/> only (no reflection, so it works with trimming and Native AOT).
/// </summary>
/// <remarks>
/// Read back, a property keeps its JSON type: a string, a <see cref="long"/> or a <see cref="double"/>, a
/// <see cref="bool"/>, <see langword="null"/>, an array as <c>object?[]</c> and an object as a dictionary.
/// That is what a target writes again in the same JSON.
/// </remarks>
internal static class LogEntryJson
{
    public static string Write(LogEntry entry)
    {
        using var writer = new StringWriter();
        OstrakonFormatters.JsonLines.Format(entry, writer);
        return writer.ToString();
    }

    /// <summary>Reads a line written by <see cref="Write"/>; <see langword="null"/> when it is not one.</summary>
    public static LogEntry? TryRead(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("timestamp", out var timestamp)
                || !root.TryGetProperty("level", out var level)
                || !Enum.TryParse<LogLevel>(level.GetString(), ignoreCase: false, out var logLevel))
            {
                return null;
            }

            var properties = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (root.TryGetProperty("properties", out var values) && values.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in values.EnumerateObject())
                {
                    properties[property.Name] = Value(property.Value);
                }
            }

            return new LogEntry(
                timestamp.GetDateTimeOffset(),
                logLevel,
                String(root, "category") ?? "",
                new EventId(root.TryGetProperty("eventId", out var id) ? id.GetInt32() : 0, String(root, "eventName")),
                String(root, "message") ?? "",
                String(root, "template"),
                properties,
                String(root, "exception"),
                String(root, "traceId"),
                String(root, "spanId"));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The level of a line, without reading the whole entry; <see langword="null"/> when it is not one.</summary>
    public static LogLevel? TryReadLevel(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.TryGetProperty("level", out var level)
                && Enum.TryParse<LogLevel>(level.GetString(), ignoreCase: false, out var logLevel)
                    ? logLevel
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? String(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? integer : (object)value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => value.EnumerateArray().Select(Value).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(p => p.Name, p => Value(p.Value), StringComparer.Ordinal),
        _ => null,
    };
}
