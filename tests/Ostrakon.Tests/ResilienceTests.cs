using System.Diagnostics;
using System.Text.Json;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class ResilienceTests
{
    [Fact]
    public async Task A_transient_failure_is_retried()
    {
        using var temp = new TempDirectory();
        var target = new FlakyTarget(failures: 2);

        await using (var logging = TestLogging.Create(temp, o => o.Configure(x => x.RetryAttempts = 3).To(target)))
        {
            logging.CreateLogger().LogInformation("Eventually written");
        }

        Assert.Equal(3, target.Attempts);
        Assert.Equal(["Eventually written"], target.Entries.Select(e => e.Message));
        Assert.Empty(temp.FallbackLines(nameof(FlakyTarget)));
    }

    [Fact]
    public async Task After_the_last_retry_the_batch_goes_to_the_fallback_file()
    {
        using var temp = new TempDirectory();
        var target = new FlakyTarget(failures: int.MaxValue);

        await using (var logging = TestLogging.Create(temp, o => o.Configure(x => x.RetryAttempts = 2).To(target)))
        {
            logging.CreateLogger("Orders").LogWarning("Order {OrderId} not saved", 42);
        }

        Assert.Equal(3, target.Attempts);
        Assert.Empty(target.Entries);

        using var json = JsonDocument.Parse(Assert.Single(temp.FallbackLines(nameof(FlakyTarget))));
        Assert.Equal("Order 42 not saved", json.RootElement.GetProperty("message").GetString());
        Assert.Equal("Orders", json.RootElement.GetProperty("category").GetString());
        Assert.Equal(42, json.RootElement.GetProperty("properties").GetProperty("OrderId").GetInt32());
    }

    [Fact]
    public async Task The_fallback_only_gets_the_levels_of_the_target()
    {
        using var temp = new TempDirectory();
        var target = new FlakyTarget(failures: int.MaxValue);

        await using (var logging = TestLogging.Create(temp, o => o.Configure(x => x.RetryAttempts = 0).To(target, LogLevel.Error)))
        {
            var logger = logging.CreateLogger();
            logger.LogInformation("not for this target");
            logger.LogError("for this target");
        }

        var line = Assert.Single(temp.FallbackLines(nameof(FlakyTarget)));
        Assert.Contains("for this target", line);
    }

    [Fact]
    public async Task A_failing_target_does_not_affect_the_others()
    {
        using var temp = new TempDirectory();
        var broken = new FlakyTarget(failures: int.MaxValue);
        var healthy = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.Configure(x => x.RetryAttempts = 1).To(broken).To(healthy)))
        {
            var logger = logging.CreateLogger();
            for (var i = 0; i < 5; i++)
            {
                logger.LogInformation("Entry {Index}", i);
            }
        }

        Assert.Equal(5, healthy.Entries.Count);
        Assert.Equal(5, temp.FallbackLines(nameof(FlakyTarget)).Length);
    }

    [Fact]
    public async Task The_circuit_opens_after_consecutive_failed_batches()
    {
        using var temp = new TempDirectory();
        var target = new FlakyTarget(failures: int.MaxValue);

        await using (var logging = TestLogging.Create(temp, o => o
            .Configure(x =>
            {
                x.RetryAttempts = 0;
                x.CircuitBreakerThreshold = 2;
                x.CircuitBreakerDuration = TimeSpan.FromHours(1);
            })
            .To(target)))
        {
            var logger = logging.CreateLogger();
            for (var i = 0; i < 4; i++)
            {
                logger.LogInformation("Batch {Index}", i);
                await logging.FlushAsync();
            }
        }

        Assert.Equal(2, target.Attempts);
        Assert.Equal(4, temp.FallbackLines(nameof(FlakyTarget)).Length);
    }

    [Fact]
    public async Task The_circuit_closes_when_a_write_succeeds_after_the_break()
    {
        using var temp = new TempDirectory();
        var target = new FlakyTarget(failures: int.MaxValue);

        await using (var logging = TestLogging.Create(temp, o => o
            .Configure(x =>
            {
                x.RetryAttempts = 0;
                x.CircuitBreakerThreshold = 1;
                x.CircuitBreakerDuration = TimeSpan.FromMilliseconds(100);
            })
            .To(target)))
        {
            var logger = logging.CreateLogger();

            logger.LogInformation("fails and opens the circuit");
            await logging.FlushAsync();

            logger.LogInformation("skipped while open");
            await logging.FlushAsync();
            Assert.Equal(1, target.Attempts);

            await Task.Delay(200);
            target.Succeed = true;
            logger.LogInformation("written after the break");
            await logging.FlushAsync();

            logger.LogInformation("written normally");
        }

        Assert.Equal(3, target.Attempts);
        Assert.Equal(["written after the break", "written normally"], target.Entries.Select(e => e.Message));
        Assert.Equal(2, temp.FallbackLines(nameof(FlakyTarget)).Length);
    }

    [Fact]
    public async Task A_factory_that_fails_is_retried_at_the_next_write()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();
        var calls = 0;

        await using (var logging = TestLogging.Create(temp, o => o.To(_ =>
            ++calls == 1 ? throw new InvalidOperationException("not ready yet") : target)))
        {
            logging.CreateLogger().LogInformation("Written by the second instance");
        }

        Assert.Equal(2, calls);
        Assert.Single(target.Entries);
    }

    [Fact]
    public async Task When_a_target_buffer_is_full_batches_go_to_the_fallback_file()
    {
        using var temp = new TempDirectory();
        var target = new BlockingTarget();

        await using (var logging = TestLogging.Create(temp, o => o
            .Configure(x =>
            {
                x.BatchSize = 1;
                x.TargetBufferCapacity = 1;
            })
            .To(target)))
        {
            var logger = logging.CreateLogger();
            for (var i = 0; i < 5; i++)
            {
                logger.LogInformation("Entry {Index}", i);
            }

            await TestData.WaitUntil(() => temp.FallbackLines(nameof(BlockingTarget)).Length >= 3);
            target.Release();
        }

        var written = target.Entries.Count;
        var diverted = temp.FallbackLines(nameof(BlockingTarget)).Length;
        Assert.Equal(5, written + diverted);
        Assert.InRange(written, 1, 2);
    }

    [Fact]
    public async Task Shutdown_stops_waiting_after_the_timeout_and_keeps_the_entries()
    {
        using var temp = new TempDirectory();
        var stopwatch = new Stopwatch();

        await using (var logging = TestLogging.Create(temp, o => o
            .Configure(x => x.ShutdownTimeout = TimeSpan.FromMilliseconds(200))
            .To(new HangingTarget())))
        {
            logging.CreateLogger().LogError("Must not be lost");
            stopwatch.Start();
        }

        stopwatch.Stop();
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(3), $"Shutdown took {stopwatch.Elapsed}.");
        Assert.Contains("Must not be lost", Assert.Single(temp.FallbackLines(nameof(HangingTarget))));
    }

    [Fact]
    public async Task Ostrakon_errors_go_to_the_self_log_file()
    {
        using var temp = new TempDirectory();

        await using (var logging = TestLogging.Create(temp, o => o.Configure(x => x.RetryAttempts = 0).To(new FlakyTarget(int.MaxValue))))
        {
            logging.CreateLogger().LogInformation("fails");
        }

        var selfLog = string.Join('\n', temp.Files("ostrakon-selflog-*.txt", "fallback")
            .SelectMany(f => TempDirectory.ReadSharedLines(temp.Combine("fallback", f))));
        Assert.Contains("Target 'FlakyTarget' could not write a batch of 1 entries", selfLog);
        Assert.Contains("Remote destination unavailable.", selfLog);
    }

    private sealed class BlockingTarget : CollectingTarget
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _release.TrySetResult();

        public override async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            await _release.Task.WaitAsync(ct);
            await base.WriteAsync(batch, ct);
        }
    }

    private sealed class HangingTarget : IOstrakonTarget
    {
        public async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
            => await Task.Delay(Timeout.Infinite, ct);
    }
}
