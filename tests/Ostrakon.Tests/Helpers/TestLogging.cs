using Microsoft.Extensions.DependencyInjection;

namespace Ostrakon.Tests.Helpers;

/// <summary>
/// A service provider with Ostrakon registered, set up for tests: every level enabled, short batch
/// interval, no retry delay and the fallback folder inside a temporary directory.
/// </summary>
internal sealed class TestLogging : IAsyncDisposable
{
    private TestLogging(ServiceProvider services)
    {
        Services = services;
        Factory = services.GetRequiredService<ILoggerFactory>();
        Provider = services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>().Single();
    }

    public ServiceProvider Services { get; }

    public ILoggerFactory Factory { get; }

    public OstrakonLoggerProvider Provider { get; }

    public static TestLogging Create(
        TempDirectory temp,
        Action<OstrakonBuilder> configure,
        Action<IServiceCollection>? services = null,
        Action<ILoggingBuilder>? logging = null)
    {
        var collection = new ServiceCollection();
        services?.Invoke(collection);
        collection.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            logging?.Invoke(builder);
            builder.AddOstrakon(o =>
            {
                UseTestDefaults(o, temp);
                configure(o);
            });
        });

        return new TestLogging(collection.BuildServiceProvider());
    }

    public static void UseTestDefaults(OstrakonBuilder builder, TempDirectory temp)
        => builder.Configure(x =>
        {
            x.FallbackPath = temp.Fallback;
            x.BatchInterval = TimeSpan.FromMilliseconds(20);
            x.RetryBaseDelay = TimeSpan.FromMilliseconds(1);
        });

    public ILogger CreateLogger(string category = "Test") => Factory.CreateLogger(category);

    public async Task FlushAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await Provider.FlushAsync(timeout.Token);
    }

    public ValueTask DisposeAsync() => Services.DisposeAsync();
}
