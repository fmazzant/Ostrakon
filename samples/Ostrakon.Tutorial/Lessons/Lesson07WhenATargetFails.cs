using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 7: a target that fails: retries with backoff, the fallback file, the circuit breaker and its half-open
/// try, and the other targets that keep writing.
/// </summary>
public sealed class Lesson07WhenATargetFails : ILesson
{
    public int Number => 7;

    public string Title => "When a target fails";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        var remote = new RemoteTarget();
        var local = new ListTarget();

        // 1. Small numbers, to see them: 2 retries, 20 ms then 40 ms apart; the circuit opens after 2 failed batches, for 1 s.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x =>
            {
                x.FallbackPath = folder.Fallback;
                x.RetryAttempts = 2;
                x.RetryBaseDelay = TimeSpan.FromMilliseconds(20);
                x.CircuitBreakerThreshold = 2;
                x.CircuitBreakerDuration = TimeSpan.FromSeconds(1);
            })
            .To(remote)
            .To(local))))
        {
            var logger = logging.CreateLogger("Shop.Orders");

            async Task LogAsync(int order)
            {
                var before = remote.Attempts;
                logger.LogInformation("Order {OrderId} created", order);
                await logging.FlushAsync();   // one entry, one batch
                var attempts = remote.Attempts - before;
                output.WriteLine($"  order {order}: {attempts} {(attempts == 1 ? "attempt" : "attempts")}, written: {remote.Written.Contains(order)}");
            }

            // 2. A short outage: two failures, then the third attempt writes the batch.
            output.WriteLine("The remote target fails twice, then answers:");
            remote.FailuresLeft = 2;
            await LogAsync(1);

            // 3. A long outage: each batch tried 3 times, then saved in the fallback file; after 2 batches, the circuit
            //    opens, and the next batch goes to the fallback file without calling the target.
            output.WriteLine("The remote target is down:");
            remote.FailuresLeft = int.MaxValue;
            await LogAsync(2);
            await LogAsync(3);
            await LogAsync(4);

            // 4. The target is back. Once the circuit has been open for its duration, one attempt decides: it closes.
            output.WriteLine("The remote target is back, the circuit half-open:");
            remote.FailuresLeft = 0;
            await Task.Delay(TimeSpan.FromMilliseconds(1100), cancellationToken);
            await LogAsync(5);
        }

        // 5. The other target never noticed.
        output.WriteLine($"The local target got: {string.Join(" ", local.Entries.Select(e => e.Properties["OrderId"]))}");

        // 6. Nothing was lost: what the remote target could not take is in the fallback file, one per target and day.
        output.WriteLine($"fallback/: {string.Join(", ", folder.Files("fallback"))}");
        foreach (var line in folder.Lines(Path.Combine("fallback", "RemoteTarget-{today}.jsonl")))
        {
            output.WriteLine($"  RemoteTarget: {JsonDocument.Parse(line).RootElement.GetProperty("message").GetString()}");
        }

        // 7. And the self-log says why. The lesson keeps the first line of each record.
        foreach (var line in folder.Lines(Path.Combine("fallback", "ostrakon-selflog-{today}.txt")).Where(l => l.Contains("[Ostrakon]", StringComparison.Ordinal)))
        {
            output.WriteLine($"  self-log: {line[(line.IndexOf("[Ostrakon]", StringComparison.Ordinal) + 11)..]}");
        }
    }

    /// <summary>A remote service that can be down: it throws while <see cref="FailuresLeft"/> is above zero.</summary>
    private sealed class RemoteTarget : IOstrakonTarget
    {
        private int _attempts;

        public int FailuresLeft { get; set; }

        public int Attempts => Volatile.Read(ref _attempts);

        public List<object?> Written { get; } = [];

        public ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            Interlocked.Increment(ref _attempts);
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new HttpRequestException("503 Service Unavailable");
            }

            Written.AddRange(batch.Select(e => e.Properties["OrderId"]));
            return default;
        }
    }
}
