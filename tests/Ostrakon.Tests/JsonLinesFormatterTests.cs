using System.Globalization;
using System.Text.Json;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class JsonLinesFormatterTests
{
    private static string Format(LogEntry entry)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        OstrakonFormatters.JsonLines.Format(entry, writer);
        return writer.ToString();
    }

    private static JsonElement Parse(LogEntry entry)
    {
        using var json = JsonDocument.Parse(Format(entry));
        return json.RootElement.Clone();
    }

    [Fact]
    public void Writes_every_field()
    {
        var timestamp = new DateTimeOffset(2026, 12, 5, 12, 45, 1, TimeSpan.Zero);
        var json = Parse(TestData.Entry(
            message: "Order 42 created",
            level: LogLevel.Warning,
            timestamp: timestamp,
            properties: new Dictionary<string, object?> { ["OrderId"] = 42 },
            exception: "System.Exception: boom",
            category: "MyApp.Orders",
            template: "Order {OrderId} created",
            eventId: new EventId(7, "Created"),
            traceId: "trace",
            spanId: "span"));

        Assert.Equal(timestamp, json.GetProperty("timestamp").GetDateTimeOffset());
        Assert.Equal("Warning", json.GetProperty("level").GetString());
        Assert.Equal("MyApp.Orders", json.GetProperty("category").GetString());
        Assert.Equal(7, json.GetProperty("eventId").GetInt32());
        Assert.Equal("Created", json.GetProperty("eventName").GetString());
        Assert.Equal("Order 42 created", json.GetProperty("message").GetString());
        Assert.Equal("Order {OrderId} created", json.GetProperty("template").GetString());
        Assert.Equal(42, json.GetProperty("properties").GetProperty("OrderId").GetInt32());
        Assert.Equal("System.Exception: boom", json.GetProperty("exception").GetString());
        Assert.Equal("trace", json.GetProperty("traceId").GetString());
        Assert.Equal("span", json.GetProperty("spanId").GetString());
    }

    [Fact]
    public void Omits_empty_fields()
    {
        var json = Parse(TestData.Entry());

        Assert.Equal(["timestamp", "level", "category", "message"], json.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void Writes_a_single_line_even_with_a_multi_line_exception()
    {
        var text = Format(TestData.Entry(message: "first\nsecond", exception: "line 1\r\nline 2"));

        Assert.DoesNotContain('\n', text);
        Assert.DoesNotContain('\r', text);
    }

    [Fact]
    public void Indented_writes_a_field_per_line_and_an_empty_line_after_the_object()
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        OstrakonFormatters.JsonIndented.Format(
            TestData.Entry(message: "Order 42", properties: new Dictionary<string, object?> { ["OrderId"] = 42 }),
            writer);
        var text = writer.ToString();

        Assert.DoesNotContain('\r', text);
        Assert.StartsWith("{\n  \"timestamp\": ", text);
        Assert.Contains("\n  \"message\": \"Order 42\",\n", text);
        Assert.Contains("\n  \"properties\": {\n    \"OrderId\": 42\n  }\n", text);
        Assert.EndsWith("\n}\n", text);
        Assert.Equal(42, JsonDocument.Parse(text).RootElement.GetProperty("properties").GetProperty("OrderId").GetInt32());
    }

    [Fact]
    public void Indented_keeps_the_line_breaks_of_a_value_escaped()
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        OstrakonFormatters.JsonIndented.Format(TestData.Entry(message: "first\nsecond"), writer);

        Assert.Contains("\"message\": \"first\\nsecond\"", writer.ToString());
    }

    [Fact]
    public void Indented_and_single_line_can_be_used_on_the_same_thread()
    {
        var entry = TestData.Entry(message: "same");
        using var indented = new StringWriter(CultureInfo.InvariantCulture);
        using var line = new StringWriter(CultureInfo.InvariantCulture);

        OstrakonFormatters.JsonIndented.Format(entry, indented);
        OstrakonFormatters.JsonLines.Format(entry, line);

        Assert.Contains('\n', indented.ToString());
        Assert.DoesNotContain('\n', line.ToString());
        Assert.Equal(
            JsonDocument.Parse(indented.ToString()).RootElement.GetProperty("message").GetString(),
            JsonDocument.Parse(line.ToString()).RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public void Keeps_non_ascii_characters_readable()
    {
        var text = Format(TestData.Entry(message: "Perché è così \"bello\" <tag>"));

        Assert.Contains("Perché è così", text);
        Assert.Equal("Perché è così \"bello\" <tag>", JsonDocument.Parse(text).RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public void Property_values_keep_their_json_type()
    {
        var id = Guid.NewGuid();
        var properties = Parse(TestData.Entry(properties: new Dictionary<string, object?>
        {
            ["Null"] = null,
            ["String"] = "text",
            ["Bool"] = true,
            ["Int"] = 1,
            ["Long"] = 10_000_000_000L,
            ["Double"] = 1.5,
            ["NaN"] = double.NaN,
            ["Decimal"] = 12.34m,
            ["Date"] = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc),
            ["Guid"] = id,
            ["Duration"] = TimeSpan.FromMinutes(90),
            ["Enum"] = LogLevel.Error,
            ["Char"] = 'x',
        })).GetProperty("properties");

        Assert.Equal(JsonValueKind.Null, properties.GetProperty("Null").ValueKind);
        Assert.Equal("text", properties.GetProperty("String").GetString());
        Assert.True(properties.GetProperty("Bool").GetBoolean());
        Assert.Equal(1, properties.GetProperty("Int").GetInt32());
        Assert.Equal(10_000_000_000L, properties.GetProperty("Long").GetInt64());
        Assert.Equal(1.5, properties.GetProperty("Double").GetDouble());
        Assert.Equal("NaN", properties.GetProperty("NaN").GetString());
        Assert.Equal(12.34m, properties.GetProperty("Decimal").GetDecimal());
        Assert.Equal(new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc), properties.GetProperty("Date").GetDateTime());
        Assert.Equal(id, properties.GetProperty("Guid").GetGuid());
        Assert.Equal("01:30:00", properties.GetProperty("Duration").GetString());
        Assert.Equal("Error", properties.GetProperty("Enum").GetString());
        Assert.Equal("x", properties.GetProperty("Char").GetString());
    }

    [Fact]
    public void Collections_become_arrays_and_objects()
    {
        var properties = Parse(TestData.Entry(properties: new Dictionary<string, object?>
        {
            ["List"] = new[] { 1, 2, 3 },
            ["Map"] = new Dictionary<string, int> { ["a"] = 1 },
            ["Pairs"] = new List<KeyValuePair<string, object?>> { new("b", "two") },
        })).GetProperty("properties");

        Assert.Equal([1, 2, 3], properties.GetProperty("List").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal(1, properties.GetProperty("Map").GetProperty("a").GetInt32());
        Assert.Equal("two", properties.GetProperty("Pairs").GetProperty("b").GetString());
    }

    [Fact]
    public void Deep_nesting_is_cut_with_ToString()
    {
        object nested = new object[] { new object[] { new object[] { new object[] { new object[] { 1 } } } } };

        var value = Parse(TestData.Entry(properties: new Dictionary<string, object?> { ["Deep"] = nested }))
            .GetProperty("properties").GetProperty("Deep");

        for (var level = 0; level < 4; level++)
        {
            value = value[0];
        }

        Assert.Equal("System.Object[]", value.GetString());
    }

    [Fact]
    public void Other_objects_use_ToString_and_never_throw()
    {
        var properties = Parse(TestData.Entry(properties: new Dictionary<string, object?>
        {
            ["Point"] = new Point(1, 2),
            ["Broken"] = new BrokenToString(),
        })).GetProperty("properties");

        Assert.Equal("Point { X = 1, Y = 2 }", properties.GetProperty("Point").GetString());
        Assert.StartsWith("(ToString failed", properties.GetProperty("Broken").GetString());
    }

    [Fact]
    public async Task Is_safe_to_use_from_many_threads()
    {
        var tasks = Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                var json = Parse(TestData.Entry(message: $"{t}-{i}"));
                Assert.Equal($"{t}-{i}", json.GetProperty("message").GetString());
            }
        }));

        await Task.WhenAll(tasks);
    }

    private sealed record Point(int X, int Y);

    private sealed class BrokenToString
    {
        public override string ToString() => throw new InvalidOperationException("no");
    }
}
