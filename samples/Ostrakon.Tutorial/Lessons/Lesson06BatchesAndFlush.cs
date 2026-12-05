using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 6: the pipeline between the logger and the targets: batches by size and by time, a flush, the shutdown.
/// </summary>
public sealed class Lesson06BatchesAndFlush : ILesson
{
    public int Number => 6;

    public string Title => "Batches, flush and shutdown";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        var target = new ListTarget();
        var seen = 0;

        string NewBatches()
        {
            var batches = target.Batches.Skip(seen).Select(b => b.Count).ToArray();
            seen += batches.Length;
            return batches.Length == 0 ? "none" : string.Join(", ", batches);
        }

        // 1. Small numbers, to see them: at most 3 entries a batch, sent at the latest 300 ms after its first entry.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x =>
            {
                x.FallbackPath = folder.Fallback;
                x.BatchSize = 3;
                x.BatchInterval = TimeSpan.FromMilliseconds(300);
            })
            .To(target))))
        {
            var logger = logging.CreateLogger("Shop.Orders");

            // 2. Seven entries, then a flush: two full batches, and the rest without waiting for the interval.
            for (var order = 1; order <= 7; order++)
            {
                logger.LogInformation("Order {OrderId} created", order);
            }

            await logging.FlushAsync();
            output.WriteLine($"7 entries, then FlushAsync: batches of {NewBatches()}");

            // 3. One entry and no flush: it leaves when the interval expires.
            logger.LogInformation("Order {OrderId} created", 8);
            output.WriteLine($"1 entry, at once: {NewBatches()}");
            await Task.Delay(TimeSpan.FromMilliseconds(800), cancellationToken);
            output.WriteLine($"1 entry, 0.8 s later: a batch of {NewBatches()}");

            // 4. Two entries, then the dispose of the logging: the shutdown writes them.
            logger.LogInformation("Order {OrderId} created", 9);
            logger.LogInformation("Order {OrderId} created", 10);
        }

        output.WriteLine($"2 entries, then the dispose: a batch of {NewBatches()}");
        output.WriteLine($"Every entry, in order: {string.Join(" ", target.Entries.Select(e => e.Properties["OrderId"]))}");
    }
}
