using System.Collections.Concurrent;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.Configuration;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Reads the <c>Logging:Ostrakon</c> configuration section, where each key turns on a target and its value
/// is that target's only required parameter. The <c>LogLevel</c> key keeps its standard meaning:
/// level filters that apply to Ostrakon only.
/// </summary>
/// <remarks>
/// Keys come from an explicit registry instead of reflection, so configuration works with
/// trimming and Native AOT. Target packages register their own key with <see cref="RegisterKey"/>.
/// </remarks>
/// <example>
/// <code>
/// "Logging": {
///   "LogLevel": { "Default": "Information" },
///   "Ostrakon": {
///     "File": true,
///     "Console": true
///   }
/// }
/// </code>
/// </example>
public static class OstrakonConfiguration
{
    /// <summary>The configuration section, inside <c>Logging</c> like those of the other providers: <c>Logging:Ostrakon</c>.</summary>
    public const string SectionPath = "Logging:Ostrakon";

    // Reserved by Microsoft.Extensions.Logging for level filters (Logging:Ostrakon:LogLevel).
    private const string LogLevelKey = "LogLevel";

    private static readonly ConcurrentDictionary<string, Action<OstrakonBuilder, string>> s_keys =
        new(StringComparer.OrdinalIgnoreCase);

    static OstrakonConfiguration()
    {
        // "File": true, or the folder for the log files.
        RegisterKey("File", static (builder, value) =>
        {
            if (IsTrue(value))
            {
                builder.ToFile();
            }
            else
            {
                builder.ToFile(f => f.Path = value);
            }
        });

        RegisterKey("Console", static (builder, _) => builder.ToConsole());
    }

    /// <summary>
    /// Registers a configuration key. When the key is present in the <c>Logging:Ostrakon</c> section
    /// (and is not <c>false</c>), <paramref name="apply"/> is called with its value.
    /// </summary>
    /// <example>
    /// <code>OstrakonConfiguration.RegisterKey("Webhook", (b, value) =&gt; b.ToWebhook(value));</code>
    /// </example>
    public static void RegisterKey(string key, Action<OstrakonBuilder, string> apply)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(apply);
        s_keys[key] = apply;
    }

    /// <summary>Whether the section has keys for Ostrakon, besides the <c>LogLevel</c> filters.</summary>
    internal static bool HasKeys(IConfiguration section) => Keys(section).Any();

    /// <summary>Applies each key of the section to <paramref name="builder"/>.</summary>
    /// <param name="builder">The builder that receives the targets.</param>
    /// <param name="section">The content of <c>Logging:Ostrakon</c>.</param>
    internal static void Apply(OstrakonBuilder builder, IConfiguration section)
    {
        foreach (var child in Keys(section))
        {
            var path = $"{SectionPath}:{child.Key}";
            var value = child.Value;
            if (value is null)
            {
                SelfLog.Write($"Configuration key '{path}' has no value and was ignored.");
                continue;
            }

            if (bool.TryParse(value, out var enabled) && !enabled)
            {
                continue;
            }

            if (!s_keys.TryGetValue(child.Key, out var apply))
            {
                SelfLog.Write($"Configuration key '{path}' is unknown and was ignored. Is the target's package installed and registered?");
                continue;
            }

            try
            {
                apply(builder, value);
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Configuration key '{path}' could not be applied.", ex);
            }
        }
    }

    private static IEnumerable<IConfigurationSection> Keys(IConfiguration section)
        => section.GetChildren().Where(static c => !string.Equals(c.Key, LogLevelKey, StringComparison.OrdinalIgnoreCase));

    private static bool IsTrue(string value) => bool.TryParse(value, out var result) && result;
}
