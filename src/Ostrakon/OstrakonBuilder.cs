using System.Diagnostics.CodeAnalysis;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Fluent API to choose where logs are written, used inside <c>AddOstrakon(o =&gt; ...)</c>.
/// </summary>
/// <remarks>
/// Target packages extend it with methods such as <c>ToFile()</c> or <c>ToCosmos(conn)</c>,
/// all built on the three <c>To</c> overloads.
/// </remarks>
public sealed class OstrakonBuilder
{
    private readonly List<TargetRegistration> _targets = [];
    private readonly List<Func<IServiceProvider, IOstrakonEnricher>> _enrichers = [];

    internal OstrakonBuilder(IServiceCollection services, OstrakonOptions? options = null)
    {
        Services = services;
        Options = options ?? new OstrakonOptions();
    }

    /// <summary>The application's services, for targets that need to register their own dependencies.</summary>
    public IServiceCollection Services { get; }

    /// <summary>The pipeline settings.</summary>
    public OstrakonOptions Options { get; }

    internal bool UseConfiguration { get; set; }

    internal IReadOnlyList<TargetRegistration> Targets => _targets;

    internal IReadOnlyList<Func<IServiceProvider, IOstrakonEnricher>> Enrichers => _enrichers;

    /// <summary>Writes to a ready-made target instance.</summary>
    /// <param name="target">The target. Ostrakon disposes it at shutdown.</param>
    /// <param name="minLevel">Only entries at this level or above reach the target.</param>
    public OstrakonBuilder To(IOstrakonTarget target, LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(target);
        return To(_ => target, minLevel);
    }

    /// <summary>Writes to a target created by the dependency injection container, with its dependencies injected.</summary>
    /// <param name="minLevel">Only entries at this level or above reach the target.</param>
    public OstrakonBuilder To<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTarget>(
        LogLevel minLevel = LogLevel.Trace)
        where TTarget : class, IOstrakonTarget
        => To(sp => ActivatorUtilities.CreateInstance<TTarget>(sp), minLevel);

    /// <summary>Writes to a target built by a factory, for targets that need both parameters and services.</summary>
    /// <param name="factory">
    /// Creates the target. It runs once, when the first entry is logged, so it may resolve
    /// services that themselves log (such as <c>HttpClient</c>). Keep it quick: I/O belongs in
    /// <see cref="OstrakonTarget.InitializeAsync"/>, which runs in the background.
    /// </param>
    /// <param name="minLevel">Only entries at this level or above reach the target.</param>
    public OstrakonBuilder To(Func<IServiceProvider, IOstrakonTarget> factory, LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _targets.Add(new TargetRegistration(factory, minLevel));
        return this;
    }

    /// <summary>Adds an enricher instance.</summary>
    public OstrakonBuilder Enrich(IOstrakonEnricher enricher)
    {
        ArgumentNullException.ThrowIfNull(enricher);
        _enrichers.Add(_ => enricher);
        return this;
    }

    /// <summary>Adds an enricher created by the dependency injection container.</summary>
    public OstrakonBuilder Enrich<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TEnricher>()
        where TEnricher : class, IOstrakonEnricher
    {
        _enrichers.Add(sp => ActivatorUtilities.CreateInstance<TEnricher>(sp));
        return this;
    }

    /// <summary>Changes the pipeline settings.</summary>
    public OstrakonBuilder Configure(Action<OstrakonOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configure(Options);
        return this;
    }
}
