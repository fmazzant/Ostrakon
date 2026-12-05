using System.Collections;
using System.Globalization;
using System.Text.Json;

namespace Mafesoft.Logging.Ostrakon.Formatting;

/// <summary>
/// Writes a property value as JSON by checking its type: primitives keep their JSON type,
/// collections become arrays or objects, anything else is written with <c>ToString()</c>.
/// </summary>
internal static class JsonValueWriter
{
    private const int MaxDepth = 4;
    private const int MaxItems = 1000;

    public static void Write(Utf8JsonWriter json, object? value, int depth = 0)
    {
        switch (value)
        {
            case null:
                json.WriteNullValue();
                break;
            case string s:
                json.WriteStringValue(s);
                break;
            case bool b:
                json.WriteBooleanValue(b);
                break;
            case int i:
                json.WriteNumberValue(i);
                break;
            case long l:
                json.WriteNumberValue(l);
                break;
            case short sh:
                json.WriteNumberValue(sh);
                break;
            case byte by:
                json.WriteNumberValue(by);
                break;
            case sbyte sb:
                json.WriteNumberValue(sb);
                break;
            case ushort us:
                json.WriteNumberValue(us);
                break;
            case uint ui:
                json.WriteNumberValue(ui);
                break;
            case ulong ul:
                json.WriteNumberValue(ul);
                break;
            case double d when double.IsFinite(d):
                json.WriteNumberValue(d);
                break;
            case float f when float.IsFinite(f):
                json.WriteNumberValue(f);
                break;
            case decimal m:
                json.WriteNumberValue(m);
                break;
            case DateTime dt:
                json.WriteStringValue(dt);
                break;
            case DateTimeOffset dto:
                json.WriteStringValue(dto);
                break;
            case Guid g:
                json.WriteStringValue(g);
                break;
            case TimeSpan ts:
                json.WriteStringValue(ts.ToString("c", CultureInfo.InvariantCulture));
                break;
            case char c:
                json.WriteStringValue(c.ToString());
                break;
            case Enum e:
                json.WriteStringValue(e.ToString());
                break;
            case IEnumerable<KeyValuePair<string, object?>> pairs when depth < MaxDepth:
                WriteObject(json, pairs, depth);
                break;
            case IDictionary dictionary when depth < MaxDepth:
                WriteDictionary(json, dictionary, depth);
                break;
            case IEnumerable sequence when depth < MaxDepth:
                WriteArray(json, sequence, depth);
                break;
            default:
                json.WriteStringValue(SafeToString(value));
                break;
        }
    }

    private static void WriteObject(Utf8JsonWriter json, IEnumerable<KeyValuePair<string, object?>> pairs, int depth)
    {
        json.WriteStartObject();
        var count = 0;
        foreach (var (key, item) in pairs)
        {
            if (++count > MaxItems)
            {
                break;
            }

            json.WritePropertyName(key);
            Write(json, item, depth + 1);
        }

        json.WriteEndObject();
    }

    private static void WriteDictionary(Utf8JsonWriter json, IDictionary dictionary, int depth)
    {
        json.WriteStartObject();
        var count = 0;
        foreach (DictionaryEntry pair in dictionary)
        {
            if (++count > MaxItems)
            {
                break;
            }

            json.WritePropertyName(SafeToString(pair.Key));
            Write(json, pair.Value, depth + 1);
        }

        json.WriteEndObject();
    }

    private static void WriteArray(Utf8JsonWriter json, IEnumerable sequence, int depth)
    {
        json.WriteStartArray();
        var count = 0;
        foreach (var item in sequence)
        {
            if (++count > MaxItems)
            {
                break;
            }

            Write(json, item, depth + 1);
        }

        json.WriteEndArray();
    }

    private static string SafeToString(object value)
    {
        try
        {
            return (value is IFormattable formattable
                ? formattable.ToString(null, CultureInfo.InvariantCulture)
                : value.ToString()) ?? string.Empty;
        }
        catch (Exception ex)
        {
            return $"(ToString failed: {ex.Message})";
        }
    }
}
