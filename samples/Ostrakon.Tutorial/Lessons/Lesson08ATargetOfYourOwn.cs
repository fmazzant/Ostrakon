using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 8: a target of your own: the one method of IOstrakonTarget, the lifecycle of OstrakonTarget, the three
/// ways to register a target, an extension method and a configuration key.
/// </summary>
public sealed class Lesson08ATargetOfYourOwn : ILesson
{
    public int Number => 8;

    public string Title => "A target of your own";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        var pager = new Pager(output);

        // 1. A key for Logging:Ostrakon, registered once, before the logging is built.
        OstrakonConfiguration.RegisterKey("Pager", (builder, value) => builder.ToPager(pager, Enum.Parse<LogLevel>(value)));

        const string json = """{ "Logging": { "Ostrakon": { "Pager": "Error" } } }""";
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

        AuditStore store;
        await using (var logging = LessonLogging.Create(
            l =>
            {
                l.AddConfiguration(configuration.GetSection("Logging"));
                l.AddOstrakon();                                       // 2. the pager, from its key
                l.AddOstrakon(o => o
                    .Configure(x => x.FallbackPath = folder.Fallback)
                    .To<AuditTarget>(LogLevel.Warning));               // 3. created by the container, with its services
            },
            services => services.AddSingleton<AuditStore>()))
        {
            store = logging.Services.GetRequiredService<AuditStore>();
            var logger = logging.CreateLogger("Shop.Payments");
            logger.LogInformation("Card authorized for order {OrderId}", 42);
            logger.LogWarning("Card of order {OrderId} expires this month", 42);
            logger.LogError("Payment for order {OrderId} failed", 43);
            await logging.FlushAsync();
            output.WriteLine("(the lesson flushed)");

            logger.LogCritical("Payments stopped: {Pending} pending", 7);
            output.WriteLine("(the lesson disposes the logging)");
        }

        output.WriteLine($"The audit store holds: {string.Join(" | ", store.Lines)}");
    }

    /// <summary>
    /// A target with a lifecycle: set up once before the first write, flushed when the application flushes, disposed
    /// at the end. Its calls are never concurrent: no lock is needed.
    /// </summary>
    public sealed class PagerTarget(Pager pager) : OstrakonTarget
    {
        private int _pending;

        public override ValueTask InitializeAsync(CancellationToken ct)
        {
            pager.Print("pager: connected");
            return default;
        }

        public override ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            foreach (var entry in batch)
            {
                pager.Print($"pager: page sent, {Show.Entry(entry)}");
            }

            _pending += batch.Count;
            return default;
        }

        public override ValueTask FlushAsync(CancellationToken ct)
        {
            pager.Print($"pager: flushed, {_pending} pages since the last flush");
            _pending = 0;
            return default;
        }

        public override ValueTask DisposeAsync()
        {
            pager.Print("pager: disconnected");
            return base.DisposeAsync();
        }
    }

    /// <summary>A target that only implements the interface, with a service from the container.</summary>
    public sealed class AuditTarget(AuditStore store) : IOstrakonTarget
    {
        public ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            foreach (var entry in batch)
            {
                store.Add(Show.Entry(entry));
            }

            return default;
        }
    }

    /// <summary>A service of the application, here a list.</summary>
    public sealed class AuditStore
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines => _lines;

        public void Add(string line) => _lines.Add(line);
    }

    /// <summary>Stands for a paging service: it prints what it is asked.</summary>
    public sealed class Pager(TextWriter output)
    {
        public void Print(string line)
        {
            lock (output)
            {
                output.WriteLine(line);
            }
        }
    }
}

/// <summary>The extension method that makes the target look like a built-in one.</summary>
public static class PagerTargetExtensions
{
    public static OstrakonBuilder ToPager(this OstrakonBuilder builder, Lesson08ATargetOfYourOwn.Pager pager, LogLevel minLevel = LogLevel.Error)
        => builder.To(new Lesson08ATargetOfYourOwn.PagerTarget(pager), minLevel);
}
