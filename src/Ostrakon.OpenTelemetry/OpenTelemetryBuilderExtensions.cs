using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>The <c>ToOpenTelemetry()</c> method and the <c>OpenTelemetry</c> configuration key.</summary>
public static class OpenTelemetryBuilderExtensions
{
    /// <summary>
    /// The key of the <c>Logging:Ostrakon</c> section that turns on this target: <c>"OpenTelemetry": "http://collector:4317"</c>,
    /// or <c>"OpenTelemetry": true</c> to take the endpoint from the <c>OTEL_EXPORTER_OTLP_*</c> environment variables (.NET Aspire).
    /// </summary>
    public const string ConfigurationKey = "OpenTelemetry";

    /// <summary>
    /// Exports the logs over OTLP to the endpoint of the standard <c>OTEL_EXPORTER_OTLP_*</c> environment variables,
    /// as set by .NET Aspire for its projects (the dashboard's endpoint, protocol and API key), or to
    /// <c>http://localhost:4317</c> without them.
    /// </summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="configure">Optional settings; what they set wins over the environment variables.</param>
    /// <param name="minLevel">Only entries at this level or above are exported.</param>
    /// <example>
    /// <code>builder.Logging.AddOstrakon(o =&gt; o.ToFile().ToOpenTelemetry());</code>
    /// </example>
    public static OstrakonBuilder ToOpenTelemetry(
        this OstrakonBuilder builder,
        Action<OpenTelemetryTargetOptions>? configure = null,
        LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new OpenTelemetryTargetOptions();
        configure?.Invoke(options);
        return builder.To(
            sp => new OpenTelemetryTarget(options, sp.GetService<IHostEnvironment>()?.ApplicationName),
            minLevel);
    }

    /// <summary>
    /// Exports the logs over OTLP to an OpenTelemetry Collector or any OTLP endpoint.
    /// </summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="endpoint">
    /// The OTLP endpoint, e.g. <c>http://collector:4317</c> (gRPC) or <c>http://collector:4318</c> (HTTP/protobuf).
    /// </param>
    /// <param name="configure">Optional settings, e.g. <c>o =&gt; o.Headers = "api-key=..."</c>.</param>
    /// <param name="minLevel">Only entries at this level or above are exported.</param>
    /// <example>
    /// <code>builder.Logging.AddOstrakon(o =&gt; o.ToFile().ToOpenTelemetry("http://collector:4317"));</code>
    /// </example>
    public static OstrakonBuilder ToOpenTelemetry(
        this OstrakonBuilder builder,
        string endpoint,
        Action<OpenTelemetryTargetOptions>? configure = null,
        LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException($"'{endpoint}' is not an absolute URL, e.g. http://collector:4317.", nameof(endpoint));
        }

        var options = new OpenTelemetryTargetOptions { Endpoint = uri };
        configure?.Invoke(options);
        return builder.To(
            sp => new OpenTelemetryTarget(options, sp.GetService<IHostEnvironment>()?.ApplicationName),
            minLevel);
    }

    /// <summary>
    /// Registers the <c>OpenTelemetry</c> key of <c>Logging:Ostrakon</c>. Runs when the assembly is loaded:
    /// Ostrakon loads it the first time it meets the key in the configuration.
    /// </summary>
#pragma warning disable CA2255 // A module initializer is how a target package registers its key without being called.
    [ModuleInitializer]
    internal static void RegisterConfigurationKey()
        => OstrakonConfiguration.RegisterKey(ConfigurationKey, static (builder, value) =>
        {
            if (bool.TryParse(value, out _))
            {
                // "OpenTelemetry": true; false never gets here.
                builder.ToOpenTelemetry();
            }
            else
            {
                builder.ToOpenTelemetry(value);
            }
        });
#pragma warning restore CA2255
}
