using System.Collections.Concurrent;
using Mafesoft.Logging.Ostrakon.Enrichers;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Configuration;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// The <see cref="ILoggerProvider"/> that connects Microsoft.Extensions.Logging to Ostrakon's pipeline.
/// Registered by <c>AddOstrakon()</c>; its alias for <c>Logging</c> configuration is <c>Ostrakon</c>.
/// </summary>
[ProviderAlias("Ostrakon")]
public sealed class OstrakonLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, OstrakonLogger> _loggers = new(StringComparer.Ordinal);
    private readonly IServiceProvider _services;
    private readonly IReadOnlyList<Func<IServiceProvider, IOstrakonEnricher>> _enricherFactories;
    private readonly Lock _enrichersLock = new();
    private IOstrakonEnricher[]? _enrichers;
    private IExternalScopeProvider? _scopeProvider;

    internal OstrakonLoggerProvider(OstrakonBuilder builder, IServiceProvider services)
    {
        _services = services;
        Options = builder.Options;

        // Before the configuration is read, so the mistakes it reports reach the self-log file, not only Debug.
        SelfLog.Directory = OstrakonPaths.Resolve(Options.FallbackPath);

        var targets = new List<TargetRegistration>(builder.Targets);
        var enrichers = new List<Func<IServiceProvider, IOstrakonEnricher>>(builder.Enrichers);

        if (builder.UseConfiguration)
        {
            // Applied to a separate builder so that the user's builder is never modified.
            var fromConfiguration = new OstrakonBuilder(builder.Services, builder.Options);
            // Logging:Ostrakon, read like the sections of the built-in providers (Logging:Console, ...):
            // it follows the Logging section wherever the application takes it from.
            var section = services.GetService<ILoggerProviderConfiguration<OstrakonLoggerProvider>>()?.Configuration;
            if (section is not null && OstrakonConfiguration.HasKeys(section))
            {
                OstrakonConfiguration.Apply(fromConfiguration, section);
            }
            else
            {
                fromConfiguration.ToFile();
            }

            targets.AddRange(fromConfiguration.Targets);
            enrichers.AddRange(fromConfiguration.Enrichers);
        }

        _enricherFactories = enrichers;
        Pipeline = new OstrakonPipeline(Options, targets, services);
    }

    internal OstrakonOptions Options { get; }

    internal OstrakonPipeline Pipeline { get; }

    internal IExternalScopeProvider? ScopeProvider => _scopeProvider;

    /// <summary>
    /// Enrichers are created on first use rather than in the constructor: the provider is built
    /// while the logger factory is being resolved, and an enricher's dependencies may need a logger.
    /// </summary>
    internal IOstrakonEnricher[] Enrichers => _enrichers ?? CreateEnrichers();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => _loggers.GetOrAdd(categoryName, static (name, provider) => new OstrakonLogger(name, provider), this);

    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

    /// <summary>
    /// Writes every pending entry to the targets and waits until they have been written,
    /// or until <paramref name="ct"/> is canceled.
    /// </summary>
    public Task FlushAsync(CancellationToken ct = default) => Pipeline.FlushAsync(ct);

    /// <inheritdoc />
    public void Dispose() => Pipeline.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Pipeline.DisposeAsync();

    private IOstrakonEnricher[] CreateEnrichers()
    {
        lock (_enrichersLock)
        {
            if (_enrichers is not null)
            {
                return _enrichers;
            }

            var list = new List<IOstrakonEnricher>(_enricherFactories.Count + 3);

            // User enrichers run first: Add() keeps the first value, so they can override the defaults.
            foreach (var factory in _enricherFactories)
            {
                try
                {
                    list.Add(factory(_services));
                }
                catch (Exception ex)
                {
                    SelfLog.Write("An enricher could not be created and will be skipped.", ex);
                }
            }

            list.Add(new TraceEnricher());
            list.Add(new MachineNameEnricher());
            list.Add(new ApplicationEnricher(_services.GetService<IHostEnvironment>()));

            return _enrichers = list.ToArray();
        }
    }
}
