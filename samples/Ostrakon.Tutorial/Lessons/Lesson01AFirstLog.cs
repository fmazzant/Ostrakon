using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>Chapter 1: Ostrakon added to the standard logging, entries written by ILogger, read back from the file.</summary>
public sealed class Lesson01AFirstLog : ILesson
{
    public int Number => 1;

    public string Title => "A first log";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();

        // 1. Ostrakon is a provider of the standard logging, added to the same ILoggingBuilder as builder.Logging.
        //    ToFile() alone writes to ./logs; the lesson gives the file a folder and a name of its own.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x => x.FallbackPath = folder.Fallback)
            .ToFile(f =>
            {
                f.Path = folder.Path;
                f.FileName = "shop";
            }))))
        {
            // 2. The application logs through ILogger, as with any provider: it never sees Ostrakon.
            var logger = logging.CreateLogger("Shop.Orders");
            logger.LogInformation("Order {OrderId} created for {Customer}", 42, "Anna");
            logger.LogWarning("Stock of {Product} is low: {Left} left", "pens", 3);
            logger.LogDebug("Cart of order {OrderId} recalculated", 42);

            // 3. The call returned at once: the entries wait in the queue, and the file does not exist yet.
            output.WriteLine($"Files right after logging: {folder.Files().Count}");
        }

        // 4. Disposing the logging (in an application: stopping the host) writes what is pending.
        output.WriteLine("Files after the dispose:");
        foreach (var file in folder.Files())
        {
            output.WriteLine($"  {file}");
        }

        // 5. One JSON object per line. The lesson hides the timestamp and the machine and application names.
        output.WriteLine("Its lines:");
        foreach (var line in folder.Lines("shop-{today}.jsonl"))
        {
            output.WriteLine($"  {Show.Json(line)}");
        }
    }
}
