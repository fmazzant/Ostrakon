using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class EnricherTests
{
    [Fact]
    public async Task Default_enrichers_add_machine_and_application()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o.To(target)))
        {
            logging.CreateLogger().LogInformation("Hello");
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal(Environment.MachineName, entry.Properties["MachineName"]);
        Assert.True(entry.Properties.ContainsKey("Application"));
        Assert.False(entry.Properties.ContainsKey("Environment"));
    }

    [Fact]
    public async Task Application_and_environment_come_from_the_host_environment()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(
            temp,
            o => o.To(target),
            services: s => s.AddSingleton<IHostEnvironment>(new FakeHostEnvironment("Billing", "Staging"))))
        {
            logging.CreateLogger().LogInformation("Hello");
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal("Billing", entry.Properties["Application"]);
        Assert.Equal("Staging", entry.Properties["Environment"]);
    }

    [Fact]
    public async Task Custom_enricher_adds_properties_but_does_not_override_arguments()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o
            .To(target)
            .Enrich(new DelegateEnricher(e =>
            {
                e.Add("Region", "eu-west");
                e.Add("OrderId", 999);
            }))))
        {
            logging.CreateLogger().LogInformation("Order {OrderId}", 1);
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal("eu-west", entry.Properties["Region"]);
        Assert.Equal(1, entry.Properties["OrderId"]);
    }

    [Fact]
    public async Task Custom_enricher_runs_before_the_defaults_and_can_replace_them()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o
            .To(target)
            .Enrich(new DelegateEnricher(e => e.Add("Application", "Custom")))))
        {
            logging.CreateLogger().LogInformation("Hello");
        }

        Assert.Equal("Custom", Assert.Single(target.Entries).Properties["Application"]);
    }

    [Fact]
    public async Task Enricher_can_be_created_by_dependency_injection()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(
            temp,
            o => o.To(target).Enrich<TenantEnricher>(),
            services: s => s.AddSingleton(new TenantContext { TenantId = "acme" })))
        {
            logging.CreateLogger().LogInformation("Hello");
        }

        Assert.Equal("acme", Assert.Single(target.Entries).Properties["TenantId"]);
    }

    [Fact]
    public async Task A_failing_enricher_does_not_stop_logging_or_the_other_enrichers()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        await using (var logging = TestLogging.Create(temp, o => o
            .To(target)
            .Enrich(new DelegateEnricher(_ => throw new InvalidOperationException("enricher bug")))
            .Enrich(new DelegateEnricher(e => e.Add("After", true)))))
        {
            logging.CreateLogger().LogInformation("Still logged");
        }

        var entry = Assert.Single(target.Entries);
        Assert.Equal("Still logged", entry.Message);
        Assert.Equal(true, entry.Properties["After"]);
        Assert.True(entry.Properties.ContainsKey("MachineName"));
    }

    [Fact]
    public async Task An_enricher_that_cannot_be_created_is_skipped()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        // TenantContext is not registered, so TenantEnricher cannot be created.
        await using (var logging = TestLogging.Create(temp, o => o.To(target).Enrich<TenantEnricher>()))
        {
            logging.CreateLogger().LogInformation("Still logged");
        }

        var entry = Assert.Single(target.Entries);
        Assert.False(entry.Properties.ContainsKey("TenantId"));
        Assert.True(entry.Properties.ContainsKey("MachineName"));
    }

    private sealed class DelegateEnricher(Action<LogEntryBuilder> enrich) : IOstrakonEnricher
    {
        public void Enrich(LogEntryBuilder entry) => enrich(entry);
    }

    public sealed class TenantContext
    {
        public string? TenantId { get; set; }
    }

    public sealed class TenantEnricher(TenantContext context) : IOstrakonEnricher
    {
        public void Enrich(LogEntryBuilder entry) => entry.Add("TenantId", context.TenantId);
    }
}
