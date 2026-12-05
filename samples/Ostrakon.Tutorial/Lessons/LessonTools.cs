using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// A new, empty folder for the files of one lesson, deleted at the end. Lessons print paths relative to it,
/// so their output is the same on every machine.
/// </summary>
internal sealed class LessonFolder : IDisposable
{
    public LessonFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ostrakon-tutorial", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>The folder for the fallback files and the self-log of the lesson.</summary>
    public string Fallback => System.IO.Path.Combine(Path, "fallback");

    /// <summary>The files of a subfolder, relative to it, sorted by name; today's date written as <c>{today}</c>.</summary>
    public IReadOnlyList<string> Files(string subfolder = "")
    {
        var folder = System.IO.Path.Combine(Path, subfolder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder)
            .Select(f => Show.Today(System.IO.Path.GetFileName(f)))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The lines of a file of the folder, its name given with <c>{today}</c> for today's date.</summary>
    public string[] Lines(string name)
        => File.ReadAllLines(System.IO.Path.Combine(Path, name.Replace("{today}", Show.TodayText, StringComparison.Ordinal)));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A file still open by a virus scanner or an indexer: the folder is in the temp folder anyway.
        }
    }
}

/// <summary>
/// Logging set up the way a host sets it up, on a service collection, with the Ostrakon provider at hand
/// to flush it. <c>builder.Logging</c> in an application is the same <see cref="ILoggingBuilder"/>.
/// </summary>
internal sealed class LessonLogging : IAsyncDisposable
{
    private LessonLogging(ServiceProvider services)
    {
        Services = services;
        Factory = services.GetRequiredService<ILoggerFactory>();
        Provider = services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>().Single();
    }

    public ServiceProvider Services { get; }

    public ILoggerFactory Factory { get; }

    public OstrakonLoggerProvider Provider { get; }

    public static LessonLogging Create(Action<ILoggingBuilder> logging, Action<IServiceCollection>? services = null)
    {
        var collection = new ServiceCollection();
        services?.Invoke(collection);
        collection.AddLogging(logging);
        return new LessonLogging(collection.BuildServiceProvider());
    }

    public ILogger CreateLogger(string category) => Factory.CreateLogger(category);

    /// <summary>Waits until every entry logged so far is written by every target.</summary>
    public async Task FlushAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await Provider.FlushAsync(timeout.Token);
    }

    /// <summary>Disposing the services disposes the provider: what is pending is written, the targets are closed.</summary>
    public ValueTask DisposeAsync() => Services.DisposeAsync();
}

/// <summary>A target that keeps what it receives, batch by batch, so a lesson can print it.</summary>
internal sealed class ListTarget : IOstrakonTarget
{
    private readonly Lock _lock = new();
    private readonly List<IReadOnlyList<LogEntry>> _batches = [];

    public IReadOnlyList<IReadOnlyList<LogEntry>> Batches
    {
        get
        {
            lock (_lock)
            {
                return _batches.ToArray();
            }
        }
    }

    public IReadOnlyList<LogEntry> Entries => Batches.SelectMany(b => b).ToArray();

    public ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        lock (_lock)
        {
            _batches.Add(batch.ToArray());
        }

        return default;
    }
}

/// <summary>Prints entries and JSON lines without what changes from a run or a machine to another.</summary>
internal static class Show
{
    /// <summary>Properties added by the built-in enrichers whose values depend on the machine and the program.</summary>
    private static readonly HashSet<string> s_hidden = ["MachineName", "Application", "Environment"];

    private static readonly JsonWriterOptions s_json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string TodayText => DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

    public static string Today(string text) => text.Replace(TodayText, "{today}", StringComparison.Ordinal);

    /// <summary><c>[INF] Shop.Orders: Order 42 created</c>.</summary>
    public static string Entry(LogEntry entry) => $"[{Level(entry.Level)}] {entry.Category}: {entry.Message}";

    /// <summary>The properties of an entry, without those of the built-in enrichers: <c>OrderId=42, Customer=Anna</c>.</summary>
    public static string Properties(LogEntry entry)
        => string.Join(", ", entry.Properties
            .Where(p => !s_hidden.Contains(p.Key))
            .Select(p => $"{p.Key}={Value(p.Value)}"));

    /// <summary>The first line of a text, such as an exception with its stack trace.</summary>
    public static string FirstLine(string? text) => text is null ? "" : text.Split('\n')[0].TrimEnd('\r');

    /// <summary>
    /// A JSON line as a file holds it, with the timestamp written as <c>…</c> and without the properties
    /// of the built-in enrichers; an exception keeps its first line.
    /// </summary>
    public static string Json(string line)
    {
        using var document = JsonDocument.Parse(line);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, s_json))
        {
            json.WriteStartObject();
            foreach (var field in document.RootElement.EnumerateObject())
            {
                switch (field.Name)
                {
                    case "timestamp":
                        json.WriteString(field.Name, "…");
                        break;
                    case "exception":
                        json.WriteString(field.Name, FirstLine(field.Value.GetString()) + " …");
                        break;
                    case "properties":
                        var shown = field.Value.EnumerateObject().Where(p => !s_hidden.Contains(p.Name)).ToArray();
                        if (shown.Length == 0)
                        {
                            break;
                        }

                        json.WriteStartObject(field.Name);
                        foreach (var property in shown)
                        {
                            property.WriteTo(json);
                        }

                        json.WriteEndObject();
                        break;
                    default:
                        field.WriteTo(json);
                        break;
                }
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string Level(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "NON",
    };

    private static string Value(object? value) => value switch
    {
        null => "null",
        string text => text,
        System.Collections.IEnumerable items => "[" + string.Join(", ", items.Cast<object?>().Select(Value)) + "]",
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };
}
