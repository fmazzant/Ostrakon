using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class PipelineTests
{
    [Fact]
    public async Task Batches_are_cut_at_the_batch_size()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using var logging = TestLogging.Create(temp, o => o
            .Configure(x =>
            {
                x.BatchSize = 10;
                x.BatchInterval = TimeSpan.FromHours(1);
            })
            .To(target));

        var logger = logging.CreateLogger();
        for (var i = 0; i < 25; i++)
        {
            logger.LogInformation("Entry {Index}", i);
        }

        await logging.FlushAsync();

        Assert.Equal([10, 10, 5], target.Batches.Select(b => b.Count));
        Assert.Equal(Enumerable.Range(0, 25), target.Entries.Select(e => (int)e.Properties["Index"]!));
    }

    [Fact]
    public async Task A_partial_batch_is_sent_when_the_interval_elapses()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using var logging = TestLogging.Create(temp, o => o
            .Configure(x => x.BatchInterval = TimeSpan.FromMilliseconds(50))
            .To(target));

        logging.CreateLogger().LogInformation("Alone");

        await TestData.WaitUntil(() => target.Entries.Count == 1);
    }

    [Fact]
    public async Task Flush_writes_pending_entries_and_flushes_the_targets()
    {
        using var temp = new TempDirectory();
        var target = new LifecycleTarget();

        await using var logging = TestLogging.Create(temp, o => o
            .Configure(x => x.BatchInterval = TimeSpan.FromHours(1))
            .To(target));

        var logger = logging.CreateLogger();
        logger.LogInformation("one");
        logger.LogInformation("two");
        logger.LogInformation("three");

        await logging.FlushAsync();

        Assert.Equal(3, target.Written);
        Assert.Equal("flush", target.Calls[^1]);
    }

    [Fact]
    public async Task Flush_before_any_entry_returns_at_once()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using var logging = TestLogging.Create(temp, o => o.To(target));

        var flush = logging.Provider.FlushAsync();
        Assert.True(flush.IsCompleted);
        await flush;
    }

    [Fact]
    public async Task Shutdown_writes_pending_entries()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o
            .Configure(x => x.BatchInterval = TimeSpan.FromHours(1))
            .To(target)))
        {
            var logger = logging.CreateLogger();
            for (var i = 0; i < 3; i++)
            {
                logger.LogInformation("Pending {Index}", i);
            }
        }

        Assert.Equal(3, target.Entries.Count);
    }

    [Fact]
    public async Task Target_lifecycle_is_initialize_write_flush_dispose()
    {
        using var temp = new TempDirectory();
        var target = new LifecycleTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            logging.CreateLogger().LogInformation("one");
            await logging.FlushAsync();
            logging.CreateLogger().LogInformation("two");
        }

        Assert.Equal(["init", "write", "flush", "write", "flush", "dispose"], target.Calls);
    }

    [Fact]
    public async Task Target_created_by_dependency_injection()
    {
        using var temp = new TempDirectory();
        var sink = new List<string>();

        await using (var logging = TestLogging.Create(
            temp,
            o => o.To<ListTarget>(),
            services: s => s.AddSingleton(sink)))
        {
            logging.CreateLogger().LogInformation("Injected");
        }

        Assert.Equal(["Injected"], sink);
    }

    [Fact]
    public async Task Target_factory_can_resolve_services_that_depend_on_logging()
    {
        using var temp = new TempDirectory();
        DependentTarget? created = null;

        await using (var logging = TestLogging.Create(
            temp,
            o => o.To(sp => created = new DependentTarget(sp.GetRequiredService<ServiceThatLogs>())),
            services: s => s.AddSingleton<ServiceThatLogs>()))
        {
            logging.CreateLogger().LogInformation("Hello");
        }

        Assert.NotNull(created);
        Assert.Equal(1, created.Written);
        Assert.Empty(temp.Files("*", "fallback"));
    }

    [Fact]
    public async Task An_application_that_logs_once_and_exits_does_not_lose_the_entry()
    {
        // Regression: the target factory used to run after the service provider was disposed.
        using var temp = new TempDirectory();
        var target = new CollectingTarget();
        ILoggerFactory? resolved = null;

        using (var factory = LoggerFactory.Create(b => b.AddOstrakon(o =>
        {
            TestLogging.UseTestDefaults(o, temp);
            o.To(sp =>
            {
                resolved = sp.GetRequiredService<ILoggerFactory>();
                return target;
            });
        })))
        {
            factory.CreateLogger("Short").LogInformation("Only entry");
        }

        await Task.Yield();
        Assert.NotNull(resolved);
        Assert.Equal(["Only entry"], target.Entries.Select(e => e.Message));
        Assert.Empty(temp.Files("*", "fallback"));
    }

    [Fact]
    public async Task WrapTargets_wraps_the_targets_of_code_and_configuration_in_the_order_given()
    {
        using var temp = new TempDirectory();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:Ostrakon:Console"] = "true" })
            .Build();
        var inner = new CollectingTarget();
        var wrapped = new List<string>();
        var services = new ServiceCollection().AddLogging(b =>
        {
            b.SetMinimumLevel(LogLevel.Trace);
            b.AddConfiguration(configuration.GetSection("Logging"));
            b.AddOstrakon(o => o
                .To(inner)
                .WrapTargets((target, _) => { wrapped.Add("first " + target.GetType().Name); return target; })
                .WrapTargets((target, _) => { wrapped.Add("second " + target.GetType().Name); return target is CollectingTarget ? new RenamingTarget(target) : target; }));
            b.AddOstrakon();
            b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
        });

        await using (var provider = services.BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<PipelineTests>>().LogInformation("Wrapped");
        }

        Assert.Equal(["first CollectingTarget", "second CollectingTarget", "first ConsoleTarget", "second ConsoleTarget"], wrapped);
        Assert.Equal("Wrapped (renamed)", Assert.Single(inner.Entries).Message);
    }

    [Fact]
    public async Task A_wrapper_that_returns_null_leaves_the_target_out_and_says_so()
    {
        using var temp = new TempDirectory();
        var inner = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(inner).WrapTargets((_, _) => null!)))
        {
            logging.CreateLogger().LogInformation("Lost");
            await logging.FlushAsync();
        }

        Assert.Empty(inner.Entries);
        Assert.Contains("A target wrapper returned null.", File.ReadAllText(Assert.Single(Directory.GetFiles(temp.Fallback, "ostrakon-selflog-*.txt"))));
    }

    /// <summary>A wrapper: writes the batch to the target it wraps with the messages changed.</summary>
    private sealed class RenamingTarget(IOstrakonTarget inner) : IOstrakonTarget
    {
        public ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
            => inner.WriteAsync(batch.Select(e => e with { Message = e.Message + " (renamed)" }).ToArray(), ct);
    }

    private sealed class ListTarget(List<string> sink) : IOstrakonTarget
    {
        public ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            sink.AddRange(batch.Select(e => e.Message));
            return default;
        }
    }

    private sealed class ServiceThatLogs(ILogger<ServiceThatLogs> logger)
    {
        public void Work() => logger.LogInformation("Working");
    }

    private sealed class DependentTarget(ServiceThatLogs service) : IOstrakonTarget
    {
        public int Written { get; private set; }

        public ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
        {
            service.Work();
            Written += batch.Count;
            return default;
        }
    }
}
