using Mafesoft.Logging.Ostrakon;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Configuration;

namespace Microsoft.Extensions.Logging;

/// <summary>
/// Adds Ostrakon to <see cref="ILoggingBuilder"/>.
/// </summary>
public static class OstrakonLoggingBuilderExtensions
{
    /// <summary>
    /// Adds Ostrakon configured from the <c>Logging:Ostrakon</c> section of the application configuration.
    /// Each key in the section turns on a target; without the section, logs go to JSON Lines files in <c>./logs</c>.
    /// </summary>
    /// <example>
    /// <code>builder.Logging.AddOstrakon();</code>
    /// </example>
    public static ILoggingBuilder AddOstrakon(this ILoggingBuilder logging)
    {
        ArgumentNullException.ThrowIfNull(logging);
        GetOrAddBuilder(logging).UseConfiguration = true;
        return logging;
    }

    /// <summary>
    /// Adds Ostrakon with the targets chosen in <paramref name="configure"/>.
    /// Log levels still come from the standard <c>Logging:LogLevel</c> configuration.
    /// </summary>
    /// <example>
    /// <code>builder.Logging.AddOstrakon(o =&gt; o.ToFile().ToConsole());</code>
    /// </example>
    public static ILoggingBuilder AddOstrakon(this ILoggingBuilder logging, Action<OstrakonBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(logging);
        ArgumentNullException.ThrowIfNull(configure);
        configure(GetOrAddBuilder(logging));
        return logging;
    }

    private static OstrakonBuilder GetOrAddBuilder(ILoggingBuilder logging)
    {
        // AddOstrakon can be called more than once: later calls add to the same builder.
        foreach (var descriptor in logging.Services)
        {
            if (descriptor.ServiceType == typeof(OstrakonBuilder) && descriptor.ImplementationInstance is OstrakonBuilder existing)
            {
                return existing;
            }
        }

        // Makes Logging:Ostrakon available to the provider (ILoggerProviderConfiguration).
        logging.AddConfiguration();

        var builder = new OstrakonBuilder(logging.Services);
        logging.Services.AddSingleton(builder);
        logging.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, OstrakonLoggerProvider>(
            sp => new OstrakonLoggerProvider(builder, sp)));
        logging.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, OstrakonHostedService>());
        return builder;
    }
}
