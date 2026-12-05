using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 2: the levels come from Logging:LogLevel, as for every provider; Logging:Ostrakon:LogLevel filters
/// Ostrakon only; the minLevel of a target filters that target only.
/// </summary>
public sealed class Lesson02LevelsAndFilters : ILesson
{
    public int Number => 2;

    public string Title => "Levels and filters";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();

        // 1. The Logging section of appsettings.json: the standard levels, and a filter for Ostrakon alone.
        const string json = """
            {
              "Logging": {
                "LogLevel": { "Default": "Information", "Shop.Payments": "Debug" },
                "Ostrakon": {
                  "LogLevel": { "Shop.Audit": "Warning" }
                }
              }
            }
            """;
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

        var everything = new ListTarget();
        var errors = new ListTarget();
        var other = new OtherProvider();

        await using (var logging = LessonLogging.Create(l =>
        {
            l.AddConfiguration(configuration.GetSection("Logging"));
            l.AddProvider(other);                                   // another provider, next to Ostrakon
            l.AddOstrakon(o => o
                .Configure(x => x.FallbackPath = folder.Fallback)
                .To(everything)                                     // 2. every entry MEL lets through
                .To(errors, minLevel: LogLevel.Error));             // 3. only Error and Critical
        }))
        {
            logging.CreateLogger("Shop.Orders").LogDebug("Cart recalculated");
            logging.CreateLogger("Shop.Orders").LogInformation("Order 42 created");
            logging.CreateLogger("Shop.Payments").LogDebug("Card authorized for order 42");
            logging.CreateLogger("Shop.Audit").LogInformation("Anna signed in");
            logging.CreateLogger("Shop.Audit").LogWarning("Anna failed to sign in 3 times");
            logging.CreateLogger("Shop.Orders").LogError("Payment for order 43 failed");
        }

        Print(output, "Target 'everything' (no minLevel):", everything.Entries.Select(Show.Entry));
        Print(output, "Target 'errors' (minLevel: Error):", errors.Entries.Select(Show.Entry));
        Print(output, "Another provider, same Logging section:", other.Lines);
    }

    private static void Print(TextWriter output, string title, IEnumerable<string> lines)
    {
        output.WriteLine(title);
        foreach (var line in lines)
        {
            output.WriteLine($"  {line}");
        }
    }

    /// <summary>A plain provider of the standard logging, to show what the other providers receive.</summary>
    private sealed class OtherProvider : ILoggerProvider
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return _lines.ToArray();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Logger(OtherProvider provider, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
                => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (provider._lines)
                {
                    provider._lines.Add($"[{Show.Level(logLevel)}] {category}: {formatter(state, exception)}");
                }
            }
        }
    }
}
