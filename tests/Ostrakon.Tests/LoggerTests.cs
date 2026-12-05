using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class LoggerTests
{
    [Fact]
    public async Task Captures_message_template_arguments_and_event()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            logging.CreateLogger("MyApp.Orders").LogInformation(
                new EventId(5, "OrderCreated"), "Order {OrderId} created for {Customer}", 42, "Anna");
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal("Order 42 created for Anna", entry.Message);
        Assert.Equal("Order {OrderId} created for {Customer}", entry.Template);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("MyApp.Orders", entry.Category);
        Assert.Equal(5, entry.EventId.Id);
        Assert.Equal("OrderCreated", entry.EventId.Name);
        Assert.Equal(42, entry.Properties["OrderId"]);
        Assert.Equal("Anna", entry.Properties["Customer"]);
        Assert.False(entry.Properties.ContainsKey("{OriginalFormat}"));
        Assert.Equal(TimeSpan.Zero, entry.Timestamp.Offset);
        Assert.Null(entry.Exception);
    }

    [Fact]
    public async Task Captures_the_exception_text()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            logging.CreateLogger().LogError(new InvalidOperationException("boom"), "Failed");
        }

        var entry = Assert.Single(target.Entries);
        Assert.Contains("System.InvalidOperationException: boom", entry.Exception);
    }

    [Fact]
    public async Task Scope_values_become_properties_inner_scopes_and_arguments_win()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            var logger = logging.CreateLogger();
            using (logger.BeginScope(new Dictionary<string, object?> { ["RequestId"] = "r-1", ["Tenant"] = "outer" }))
            using (logger.BeginScope(new Dictionary<string, object?> { ["Tenant"] = "inner", ["OrderId"] = 0 }))
            using (logger.BeginScope("plain text scope"))
            {
                logger.LogInformation("Order {OrderId}", 7);
            }

            logger.LogInformation("Outside");
        }

        var inside = target.Entries[0];
        Assert.Equal("r-1", inside.Properties["RequestId"]);
        Assert.Equal("inner", inside.Properties["Tenant"]);
        Assert.Equal(7, inside.Properties["OrderId"]);
        Assert.Equal(["plain text scope"], Assert.IsType<string[]>(inside.Properties["Scope"]));

        var outside = target.Entries[1];
        Assert.False(outside.Properties.ContainsKey("RequestId"));
        Assert.False(outside.Properties.ContainsKey("Scope"));
    }

    [Fact]
    public async Task Templated_scopes_add_their_arguments()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            var logger = logging.CreateLogger();
            using (logger.BeginScope("Processing batch {BatchId}", 12))
            {
                logger.LogInformation("Inside");
            }
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal(12, entry.Properties["BatchId"]);
        Assert.False(entry.Properties.ContainsKey("{OriginalFormat}"));
    }

    [Fact]
    public async Task Trace_and_span_come_from_the_current_activity()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();
        string traceId;
        string spanId;

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            var logger = logging.CreateLogger();
            logger.LogInformation("No activity");

            using var activity = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start();
            traceId = activity.TraceId.ToHexString();
            spanId = activity.SpanId.ToHexString();
            logger.LogInformation("With activity");
        }

        Assert.Null(target.Entries[0].TraceId);
        Assert.Null(target.Entries[0].SpanId);
        Assert.Equal(traceId, target.Entries[1].TraceId);
        Assert.Equal(spanId, target.Entries[1].SpanId);
    }

    [Fact]
    public async Task Activity_tracking_scope_fills_the_trace_fields_instead_of_properties()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();
        string traceId;

        await using (var logging = TestLogging.Create(
            temp,
            o => o.To(target),
            logging: b => b.Configure(f => f.ActivityTrackingOptions =
                ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId | ActivityTrackingOptions.ParentId)))
        {
            using var activity = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start();
            traceId = activity.TraceId.ToHexString();
            logging.CreateLogger().LogInformation("With activity");
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal(traceId, entry.TraceId);
        Assert.False(entry.Properties.ContainsKey("TraceId"));
        Assert.False(entry.Properties.ContainsKey("SpanId"));
        Assert.True(entry.Properties.ContainsKey("ParentId"));
    }

    [Fact]
    public async Task Levels_are_filtered_by_the_standard_logging_configuration()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target), logging: b => b.SetMinimumLevel(LogLevel.Warning)))
        {
            var logger = logging.CreateLogger();
            logger.LogDebug("debug");
            logger.LogInformation("information");
            logger.LogWarning("warning");
        }

        Assert.Equal(["warning"], target.Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task Each_target_receives_only_its_minimum_level_and_above()
    {
        using var temp = new TempDirectory();
        var all = new CollectingTarget();
        var errors = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(all).To(errors, LogLevel.Error)))
        {
            var logger = logging.CreateLogger();
            logger.LogTrace("trace");
            logger.LogInformation("information");
            logger.LogError("error");
            logger.LogCritical("critical");
        }

        Assert.Equal(4, all.Entries.Count);
        Assert.Equal(["error", "critical"], errors.Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task Calling_AddOstrakon_twice_adds_to_the_same_provider()
    {
        using var temp = new TempDirectory();
        var first = new CollectingTarget();
        var second = new CollectingTarget();

        var services = new ServiceCollection();
        services.AddLogging(b =>
        {
            b.AddOstrakon(o =>
            {
                TestLogging.UseTestDefaults(o, temp);
                o.To(first);
            });
            b.AddOstrakon(o => o.To(second));
        });

        await using (var provider = services.BuildServiceProvider())
        {
            Assert.Single(provider.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>());
            provider.GetRequiredService<ILogger<LoggerTests>>().LogInformation("Once");
        }

        Assert.Single(first.Entries);
        Assert.Single(second.Entries);
    }

    [Fact]
    public async Task Entries_logged_while_a_target_writes_are_ignored()
    {
        using var temp = new TempDirectory();
        var target = new SelfLoggingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            target.Factory = logging.Factory;
            logging.CreateLogger().LogInformation("From the application");
            await logging.FlushAsync();
            await Task.Delay(100);
        }

        Assert.Equal(["From the application"], target.Entries.Select(e => e.Message));
    }

    [Fact]
    public void Logger_reports_None_as_disabled_and_supports_scopes()
    {
        using var temp = new TempDirectory();
        var provider = new ServiceCollection()
            .AddLogging(b => b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp)))
            .BuildServiceProvider();

        using (provider)
        {
            var logger = provider.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>().Single().CreateLogger("Direct");
            Assert.False(logger.IsEnabled(LogLevel.None));
            Assert.True(logger.IsEnabled(LogLevel.Trace));
        }
    }

    [Fact]
    public async Task Logging_without_targets_does_nothing()
    {
        using var temp = new TempDirectory();

        await using (var logging = TestLogging.Create(temp, _ => { }))
        {
            logging.CreateLogger().LogError("Nowhere to go");
            await logging.FlushAsync();
        }

        Assert.Empty(temp.Files("*", "fallback"));
    }

    [Fact]
    public async Task Entries_logged_after_shutdown_are_ignored()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();
        var logging = TestLogging.Create(temp, o => o.To(target));
        var logger = logging.CreateLogger();

        logger.LogInformation("before");
        await logging.DisposeAsync();
        logger.LogInformation("after");

        Assert.Equal(["before"], target.Entries.Select(e => e.Message));
    }

    private sealed class SelfLoggingTarget : CollectingTarget
    {
        public ILoggerFactory? Factory { get; set; }

        public override ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            Factory?.CreateLogger("Inside").LogWarning("Logged from inside a target");
            return base.WriteAsync(batch, ct);
        }
    }
}
