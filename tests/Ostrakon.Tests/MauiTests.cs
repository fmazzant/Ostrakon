using Mafesoft.Logging.Ostrakon.Maui;
using Microsoft.Extensions.DependencyInjection;
using Ostrakon.Tests.Helpers;
using MauiWindow = Microsoft.Maui.Controls.Window;

namespace Ostrakon.Tests;

public class MauiTests
{
    /// <summary>A target that is offline until <see cref="Online"/> is set.</summary>
    private sealed class RemoteTarget : CollectingTarget
    {
        public bool Online { get; set; }

        public int Attempts { get; private set; }

        public override ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            Attempts++;
            return Online ? base.WriteAsync(batch, ct) : throw new HttpRequestException("No network.");
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        public long Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now;

        public void Advance(TimeSpan by) => Now += by.Ticks;
    }

    private static OfflineBufferTarget Buffer(TempDirectory temp, IOstrakonTarget inner, ManualTime? time = null, long maxBytes = 5 * 1024 * 1024)
        => new(inner, temp.Combine("buffer"), maxBytes, TimeSpan.FromSeconds(30), time ?? new ManualTime());

    private static LogEntry[] Entries(params string[] messages) => messages.Select(m => TestData.Entry(m)).ToArray();

    private static string[] Messages(IEnumerable<LogEntry> entries) => entries.Select(e => e.Message).ToArray();

    [Fact]
    public async Task Online_a_batch_is_sent_straight_away_and_nothing_is_written_to_disk()
    {
        using var temp = new TempDirectory();
        var remote = new RemoteTarget { Online = true };
        await using var buffer = Buffer(temp, remote);
        await buffer.InitializeAsync(CancellationToken.None);

        await buffer.WriteAsync(Entries("a", "b"), CancellationToken.None);

        Assert.Equal(["a", "b"], Messages(remote.Entries));
        Assert.False(buffer.HasPending);
        Assert.False(File.Exists(buffer.Path));
    }

    [Fact]
    public async Task Offline_the_batches_wait_on_disk_and_are_sent_in_order_when_the_target_answers_again()
    {
        using var temp = new TempDirectory();
        var time = new ManualTime();
        var remote = new RemoteTarget();
        await using var buffer = Buffer(temp, remote, time);
        await buffer.InitializeAsync(CancellationToken.None);

        await buffer.WriteAsync(Entries("a", "b"), CancellationToken.None);   // fails: no exception, on disk
        await buffer.WriteAsync(Entries("c"), CancellationToken.None);        // within the retry interval: not tried
        Assert.Equal(1, remote.Attempts);
        Assert.Equal(3, File.ReadAllLines(buffer.Path).Length);
        Assert.EndsWith(Path.Combine("buffer", "RemoteTarget.jsonl"), buffer.Path);

        remote.Online = true;
        await buffer.WriteAsync(Entries("d"), CancellationToken.None);        // still within the interval
        Assert.Empty(remote.Entries);

        time.Advance(TimeSpan.FromSeconds(31));
        await buffer.WriteAsync(Entries("e"), CancellationToken.None);

        Assert.Equal(["a", "b", "c", "d", "e"], Messages(remote.Entries));
        Assert.False(buffer.HasPending);
    }

    [Fact]
    public async Task A_flush_always_tries_to_send_what_is_on_disk()
    {
        using var temp = new TempDirectory();
        var remote = new RemoteTarget();
        await using var buffer = Buffer(temp, remote);
        await buffer.InitializeAsync(CancellationToken.None);
        await buffer.WriteAsync(Entries("a"), CancellationToken.None);

        remote.Online = true;
        await buffer.FlushAsync(CancellationToken.None);

        Assert.Equal(["a"], Messages(remote.Entries));
        Assert.False(buffer.HasPending);
    }

    [Fact]
    public async Task What_a_previous_run_left_on_disk_is_sent_with_its_values()
    {
        using var temp = new TempDirectory();
        var timestamp = new DateTimeOffset(2026, 12, 5, 10, 30, 0, TimeSpan.FromHours(1));
        await using (var offline = Buffer(temp, new RemoteTarget()))
        {
            await offline.InitializeAsync(CancellationToken.None);
            await offline.WriteAsync(
            [
                TestData.Entry("Order 42 created", LogLevel.Warning, timestamp, new Dictionary<string, object?>
                {
                    ["OrderId"] = 42, ["Total"] = 9.5, ["Paid"] = true, ["Note"] = null, ["Tags"] = new[] { "a", "b" },
                    ["Customer"] = new Dictionary<string, object?> { ["Name"] = "Anna" },
                }, "System.Exception: boom", "Shop.Orders", "Order {OrderId} created", new EventId(7, "Created"),
                "0af7651916cd43dd8448eb211c80319c", "b7ad6b7169203331"),
            ], CancellationToken.None);
        }

        var remote = new RemoteTarget { Online = true };
        await using var next = Buffer(temp, remote);
        await next.InitializeAsync(CancellationToken.None);
        await next.FlushAsync(CancellationToken.None);

        var entry = Assert.Single(remote.Entries);
        Assert.Equal(timestamp, entry.Timestamp);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("Shop.Orders", entry.Category);
        Assert.Equal(new EventId(7, "Created"), entry.EventId);
        Assert.Equal("Order {OrderId} created", entry.Template);
        Assert.Equal("System.Exception: boom", entry.Exception);
        Assert.Equal("0af7651916cd43dd8448eb211c80319c", entry.TraceId);
        Assert.Equal("b7ad6b7169203331", entry.SpanId);
        Assert.Equal(42L, entry.Properties["OrderId"]);
        Assert.Equal(9.5, entry.Properties["Total"]);
        Assert.Equal(true, entry.Properties["Paid"]);
        Assert.Null(entry.Properties["Note"]);
        Assert.Equal(new object?[] { "a", "b" }, entry.Properties["Tags"]);
        Assert.Equal("Anna", Assert.IsType<Dictionary<string, object?>>(entry.Properties["Customer"])["Name"]);
        Assert.Equal(LogEntryJson.Write(TestData.Entry("x", timestamp: timestamp)), LogEntryJson.Write(LogEntryJson.TryRead(LogEntryJson.Write(TestData.Entry("x", timestamp: timestamp)))!));
    }

    [Fact]
    public async Task A_line_cut_short_is_skipped()
    {
        using var temp = new TempDirectory();
        var remote = new RemoteTarget { Online = true };
        await using var buffer = Buffer(temp, remote);
        Directory.CreateDirectory(Path.GetDirectoryName(buffer.Path)!);
        File.WriteAllText(buffer.Path, LogEntryJson.Write(TestData.Entry("whole")) + "\n{\"timestamp\":\"2026-12-05T10:3\n");

        await buffer.InitializeAsync(CancellationToken.None);
        await buffer.FlushAsync(CancellationToken.None);

        Assert.Equal(["whole"], Messages(remote.Entries));
        Assert.False(buffer.HasPending);
    }

    [Fact]
    public async Task A_full_buffer_drops_the_oldest_low_levels_first()
    {
        using var temp = new TempDirectory();
        var remote = new RemoteTarget();
        var lineBytes = LogEntryJson.Write(TestData.Entry("x-00", LogLevel.Debug)).Length + 1;
        await using var buffer = Buffer(temp, remote, maxBytes: lineBytes * 10);
        await buffer.InitializeAsync(CancellationToken.None);

        // 4 errors, 4 debug, 4 information: 12 lines in a buffer of 10, trimmed to 8.
        var entries = Enumerable.Range(0, 12)
            .Select(i => TestData.Entry($"x-{i:00}", (i % 3) switch { 0 => LogLevel.Error, 1 => LogLevel.Debug, _ => LogLevel.Information }))
            .ToArray();
        await buffer.WriteAsync(entries, CancellationToken.None);

        var kept = File.ReadAllLines(buffer.Path).Select(l => LogEntryJson.TryRead(l)!).ToArray();
        Assert.Equal(12 - kept.Length, buffer.Dropped);
        Assert.True(new FileInfo(buffer.Path).Length <= lineBytes * 8);
        Assert.DoesNotContain(kept, e => e.Level == LogLevel.Debug);
        Assert.Equal(4, kept.Count(e => e.Level == LogLevel.Error));

        // Among the information entries, the oldest went first.
        var information = entries.Where(e => e.Level == LogLevel.Information).Select(e => e.Message).ToArray();
        var keptInformation = kept.Where(e => e.Level == LogLevel.Information).Select(e => e.Message).ToArray();
        Assert.Equal(information[^keptInformation.Length..], keptInformation);
    }

    [Fact]
    public async Task Two_targets_of_the_same_type_get_their_own_file_until_they_are_disposed()
    {
        using var temp = new TempDirectory();
        var first = Buffer(temp, new RemoteTarget());
        var second = Buffer(temp, new RemoteTarget());

        Assert.EndsWith("RemoteTarget.jsonl", first.Path);
        Assert.EndsWith("RemoteTarget-2.jsonl", second.Path);

        await first.DisposeAsync();
        await using var third = Buffer(temp, new RemoteTarget());
        Assert.Equal(first.Path, third.Path);
        await second.DisposeAsync();
    }

    [Fact]
    public async Task The_buffer_initializes_flushes_and_disposes_the_target_it_wraps()
    {
        using var temp = new TempDirectory();
        var inner = new LifecycleTarget();
        var buffer = Buffer(temp, inner);

        await buffer.InitializeAsync(CancellationToken.None);
        await buffer.WriteAsync(Entries("a"), CancellationToken.None);
        await buffer.FlushAsync(CancellationToken.None);
        await buffer.DisposeAsync();

        Assert.Equal(["init", "write", "flush", "dispose"], inner.Calls);
    }

    [Fact]
    public async Task UseMauiDefaults_buffers_the_remote_targets_only_and_adds_the_session()
    {
        using var temp = new TempDirectory();
        var remote = new RemoteTarget();
        var local = new CollectingTarget();
        var logFolder = temp.Combine("app-data", "logs");

        await using (var logging = TestLogging.Create(temp, o =>
        {
            MauiBuilderExtensions.UseMauiDefaults(o, new MauiDefaultsOptions { LogFolder = logFolder }, hookWindows: false);
            o.Configure(x => x.RetryBaseDelay = TimeSpan.FromMilliseconds(1));
            o.To(remote).To(local, LogLevel.Warning);
        }))
        {
            logging.CreateLogger("App").LogWarning("Sync failed");
            await logging.FlushAsync();
        }

        // The remote target was offline: its batch is in the buffer, with no retry and no fallback file.
        var buffered = File.ReadAllLines(Path.Combine(logFolder, "buffer", "RemoteTarget.jsonl"));
        Assert.Equal("Sync failed", LogEntryJson.TryRead(Assert.Single(buffered))!.Message);
        Assert.Equal(3, remote.Attempts);   // the write, the flush and the flush at shutdown: no retries
        Assert.False(Directory.Exists(Path.Combine(logFolder, "fallback")) && Directory.GetFiles(Path.Combine(logFolder, "fallback"), "*.jsonl").Length > 0);

        // The local target is not wrapped; the session id is on every entry, the device values only on a device.
        var entry = Assert.Single(local.Entries);
        Assert.Matches("^[0-9a-f]{32}$", Assert.IsType<string>(entry.Properties["SessionId"]));
        Assert.False(entry.Properties.ContainsKey("DeviceModel"));
    }

    [Fact]
    public void UseMauiDefaults_puts_the_fallback_folder_in_the_log_folder()
    {
        var builder = new OstrakonBuilder(new ServiceCollection());

        MauiBuilderExtensions.UseMauiDefaults(builder, new MauiDefaultsOptions { LogFolder = Path.Combine("data", "logs"), OfflineBuffer = false, DeviceProperties = false }, hookWindows: false);

        Assert.Equal(Path.Combine("data", "logs", "fallback"), builder.Options.FallbackPath);
        Assert.Empty(builder.Options.TargetWrappers);
        Assert.Empty(builder.Enrichers);
    }

    [Fact]
    public void The_device_enricher_adds_its_values_without_replacing_those_of_the_entry()
    {
        var enricher = new DeviceEnricher([new("Platform", "Android"), new("DeviceModel", "Pixel 9")]);
        var entry = new LogEntryBuilder(DateTimeOffset.UtcNow, LogLevel.Information, "App", default, "Hello", null);
        entry.Add("Platform", "from the call");

        enricher.Enrich(entry);

        Assert.Equal("from the call", entry.Properties["Platform"]);
        Assert.Equal("Pixel 9", entry.Properties["DeviceModel"]);
    }

    [Fact]
    public void Off_a_device_the_enricher_keeps_only_the_session()
        => Assert.Equal(["SessionId"], DeviceEnricher.FromDevice().Properties.Select(p => p.Key));

    [Fact]
    public async Task A_window_that_stops_or_is_destroyed_flushes_once_per_event()
    {
        var window = new MauiWindow();
        var flushes = 0;

        MauiLifecycle.Attach(window, () => { Interlocked.Increment(ref flushes); return Task.CompletedTask; });
        MauiLifecycle.Attach(window, () => throw new InvalidOperationException("attached twice"));
        ((Microsoft.Maui.IWindow)window).Stopped();
        ((Microsoft.Maui.IWindow)window).Destroying();

        await TestData.WaitUntil(() => Volatile.Read(ref flushes) == 2);
    }

    [Fact]
    public async Task A_failed_flush_never_reaches_the_window()
    {
        var window = new MauiWindow();
        var called = false;
        MauiLifecycle.Attach(window, () => { called = true; throw new IOException("disk full"); });

        ((Microsoft.Maui.IWindow)window).Stopped();

        await TestData.WaitUntil(() => called);
    }
}
