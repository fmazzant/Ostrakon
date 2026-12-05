using System.Collections.Concurrent;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.Configuration;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Reads the <c>Ostrakon</c> configuration section, where each key turns on a target and its value
/// is that target's only required parameter.
/// </summary>
/// <remarks>
/// Keys come from an explicit registry instead of reflection, so configuration works with
/// trimming and Native AOT. Target packages register their own key with <see cref="RegisterKey"/>.
/// </remarks>
/// <example>
/// <code>
/// "Ostrakon": {
///   "File": true,
///   "Console": true
/// }
/// </code>
/// </example>
public static class OstrakonConfiguration
{
    /// <summary>The name of the configuration section: <c>Ostrakon</c>.</summary>
    public const string SectionName = "Ostrakon";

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
    /// Registers a configuration key. When the key is present in the <c>Ostrakon</c> section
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

    internal static void Apply(OstrakonBuilder builder, IConfigurationSection section)
    {
        foreach (var child in section.GetChildren())
        {
            var value = child.Value;
            if (value is null)
            {
                SelfLog.Write($"Configuration key '{child.Path}' has no value and was ignored.");
                continue;
            }

            if (bool.TryParse(value, out var enabled) && !enabled)
            {
                continue;
            }

            if (!s_keys.TryGetValue(child.Key, out var apply))
            {
                SelfLog.Write($"Configuration key '{child.Path}' is unknown and was ignored. Is the target's package installed and registered?");
                continue;
            }

            try
            {
                apply(builder, value);
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Configuration key '{child.Path}' could not be applied.", ex);
            }
        }
    }

    private static bool IsTrue(string value) => bool.TryParse(value, out var result) && result;
}
