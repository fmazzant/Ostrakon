using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 9: enrichers add data to every entry, before any target sees it; formatters decide the text of the
/// file and console targets.
/// </summary>
public sealed class Lesson09EnrichersAndFormatters : ILesson
{
    public int Number => 9;

    public string Title => "Enrichers and formatters";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        var target = new ListTarget();

        await using (var logging = LessonLogging.Create(
            l => l.AddOstrakon(o => o
                .Configure(x => x.FallbackPath = folder.Fallback)
                .Enrich<TenantEnricher>()                                   // 1. created by the container
                .Enrich(new VersionEnricher("2.4.1"))                       // 2. a ready-made instance
                .To(target)
                .ToFile(f =>
                {
                    f.Path = folder.Path;
                    f.FileName = "shop";
                    f.Formatter = new SemicolonFormatter();                 // 3. a format of your own
                    f.FileExtension = ".csv";
                })),
            services => services.AddSingleton<CurrentTenant>()))
        {
            var tenant = logging.Services.GetRequiredService<CurrentTenant>();
            var logger = logging.CreateLogger("Shop.Orders");

            tenant.Name = "contoso";
            logger.LogInformation("Order {OrderId} created", 42);

            tenant.Name = "fabrikam";
            logger.LogInformation("Order {OrderId} created for {Tenant}", 7, "northwind");   // the argument wins

            tenant.Name = null;
            logger.LogWarning("Nightly cleanup started");
        }

        // 4. Every entry carries what the enrichers added, the built-in ones included.
        foreach (var entry in target.Entries)
        {
            output.WriteLine(Show.Entry(entry));
            output.WriteLine($"  {Show.Properties(entry)}");
            output.WriteLine($"  every property: {string.Join(", ", entry.Properties.Keys)}");
        }

        // 5. The file, in the format of the formatter.
        output.WriteLine("shop-{today}.csv:");
        foreach (var line in folder.Lines("shop-{today}.csv"))
        {
            output.WriteLine($"  {line}");
        }
    }

    /// <summary>A service of the application: the tenant of the request being served.</summary>
    public sealed class CurrentTenant
    {
        private readonly AsyncLocal<string?> _name = new();

        public string? Name
        {
            get => _name.Value;
            set => _name.Value = value;
        }
    }

    /// <summary>
    /// Adds the tenant. It runs on the thread that logs, so it sees the tenant of that request; keep it fast.
    /// </summary>
    public sealed class TenantEnricher(CurrentTenant tenant) : IOstrakonEnricher
    {
        public void Enrich(LogEntryBuilder entry)
        {
            if (tenant.Name is { } name)
            {
                entry.Add("Tenant", name);   // Add keeps a value already there: the message arguments win
            }
        }
    }

    /// <summary>Adds the same value to every entry.</summary>
    public sealed class VersionEnricher(string version) : IOstrakonEnricher
    {
        public void Enrich(LogEntryBuilder entry) => entry.Add("Version", version);
    }

    /// <summary><c>Information;Shop.Orders;Order 42 created</c>. Thread-safe: it keeps no state.</summary>
    public sealed class SemicolonFormatter : IOstrakonFormatter
    {
        public void Format(LogEntry entry, TextWriter writer)
        {
            writer.Write(entry.Level);
            writer.Write(';');
            writer.Write(entry.Category);
            writer.Write(';');
            writer.Write(entry.Message);
            writer.Write(';');
            writer.Write(entry.Properties.TryGetValue("Tenant", out var tenant) ? tenant : "-");
        }
    }
}
