using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>The <c>ToHttp()</c> method and the <c>Http</c> configuration key.</summary>
public static class HttpBuilderExtensions
{
    /// <summary>
    /// The key of the <c>Logging:Ostrakon</c> section that turns on this target: <c>"Http": "https://logs.example.com/ingest"</c>,
    /// or an object with the settings, <c>"Http": { "Url": "...", "Headers": { "X-Api-Key": "..." } }</c>.
    /// </summary>
    public const string ConfigurationKey = "Http";

    /// <summary>
    /// POSTs the logs to a collection endpoint of your own: one request per batch, a JSON array of entries
    /// compressed with gzip.
    /// </summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="url">The endpoint, e.g. <c>https://logs.example.com/ingest</c>.</param>
    /// <param name="configure">Optional settings, e.g. <c>h =&gt; h.Headers["X-Api-Key"] = key</c>.</param>
    /// <param name="minLevel">Only entries at this level or above are sent.</param>
    /// <example>
    /// <code>builder.Logging.AddOstrakon(o =&gt; o.ToFile().ToHttp("https://logs.example.com/ingest"));</code>
    /// </example>
    public static OstrakonBuilder ToHttp(
        this OstrakonBuilder builder,
        string url,
        Action<HttpTargetOptions>? configure = null,
        LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException($"'{url}' is not an absolute http or https URL, e.g. https://logs.example.com/ingest.", nameof(url));
        }

        var options = new HttpTargetOptions { Url = uri };
        configure?.Invoke(options);

        // Checked now rather than at the first entry: a wrong URL set in configure shows up at startup.
        _ = new HttpTarget(options);
        return builder.To(_ => new HttpTarget(options), minLevel);
    }

    /// <summary>
    /// Registers the <c>Http</c> key of <c>Logging:Ostrakon</c>. Runs when the assembly is loaded:
    /// Ostrakon loads it the first time it meets the key in the configuration.
    /// </summary>
#pragma warning disable CA2255 // A module initializer is how a target package registers its key without being called.
    [ModuleInitializer]
    internal static void RegisterConfigurationKey()
        => OstrakonConfiguration.RegisterSection(ConfigurationKey, Apply);
#pragma warning restore CA2255

    /// <summary>
    /// <c>"Http": "url"</c>, or an object with <c>Url</c>, <c>Headers</c>, <c>Compress</c> and <c>Timeout</c>, read one
    /// by one without the configuration binder. A wrong value throws: Ostrakon reports it in the self-log and skips the target.
    /// </summary>
    internal static void Apply(OstrakonBuilder builder, IConfigurationSection section)
    {
        if (section.Value is { } url)
        {
            builder.ToHttp(url);
            return;
        }

        builder.ToHttp(
            section["Url"] ?? throw new ArgumentException($"'{section.Path}' has no Url."),
            options =>
            {
                foreach (var setting in section.GetChildren())
                {
                    var value = setting.Value;
                    switch (setting.Key.ToUpperInvariant())
                    {
                        case "URL":
                            break;
                        case "HEADERS":
                            foreach (var header in setting.GetChildren())
                            {
                                options.Headers[header.Key] = header.Value ?? "";
                            }

                            break;
                        case "COMPRESS" when bool.TryParse(value, out var compress):
                            options.Compress = compress;
                            break;
                        case "TIMEOUT" when TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var timeout):
                            options.Timeout = timeout;
                            break;
                        default:
                            throw new ArgumentException($"'{setting.Path}' has an unknown name or an invalid value '{value}'.");
                    }
                }
            });
    }
}
