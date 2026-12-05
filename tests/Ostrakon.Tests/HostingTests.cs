using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class HostingTests
{
    private static IHost BuildHost(TempDirectory temp, CollectingTarget target)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = "HostedApp",
            EnvironmentName = "Staging",
        });
        builder.Logging.ClearProviders();
        builder.Logging.AddOstrakon(o =>
        {
            TestLogging.UseTestDefaults(o, temp);
            o.Configure(x => x.BatchInterval = TimeSpan.FromHours(1)).To(target);
        });
        builder.Logging.AddOstrakon(o => o.ToConsole(minLevel: LogLevel.None));
        return builder.Build();
    }

    [Fact]
    public async Task Stopping_the_host_flushes_pending_entries()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();
        using var host = BuildHost(temp, target);

        await host.StartAsync();
        host.Services.GetRequiredService<ILogger<HostingTests>>().LogInformation("Before stop");
        await host.StopAsync();

        // Written by the hosted service at stop, before the host is disposed.
        Assert.Contains(target.Entries, e => e.Message == "Before stop");
    }

    [Fact]
    public async Task Entries_carry_the_host_application_and_environment()
    {
        using var temp = new TempDirectory();
        var target = new CollectingTarget();

        using (var host = BuildHost(temp, target))
        {
            await host.StartAsync();
            host.Services.GetRequiredService<ILogger<HostingTests>>().LogInformation("Hello");
            await host.StopAsync();
        }

        var entry = target.Entries.Single(e => e.Message == "Hello");
        Assert.Equal("HostedApp", entry.Properties["Application"]);
        Assert.Equal("Staging", entry.Properties["Environment"]);
    }

    [Fact]
    public void Provider_and_hosted_service_are_registered_once()
    {
        using var temp = new TempDirectory();
        using var host = BuildHost(temp, new CollectingTarget());

        Assert.Single(host.Services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>());
        Assert.Single(host.Services.GetServices<IHostedService>().OfType<OstrakonHostedService>());
    }
}
