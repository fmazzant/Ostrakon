using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.Configuration;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Reads the <c>Logging:Ostrakon</c> configuration section, where each key turns on a target and its value
/// is that target's only required parameter. <c>File</c> and <c>Console</c> also accept an object with their
/// settings, such as <c>"File": { "Path": "D:/logs", "Formatter": "PlainText" }</c>. The <c>LogLevel</c> key
/// keeps its standard meaning: level filters that apply to Ostrakon only.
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
///     "File": { "Path": "D:/logs", "Formatter": "PlainText", "RetainDays": 30 },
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

    // The official target packages: Mafesoft.Logging.Ostrakon.{Key}, e.g. Mafesoft.Logging.Ostrakon.OpenTelemetry.
    private const string PackagePrefix = "Mafesoft.Logging.Ostrakon.";

    // The signature of the zero-config file target, used when the section has no keys.
    private const string DefaultSignature = "(default)";

    private static readonly ConcurrentDictionary<string, Action<OstrakonBuilder, IConfigurationSection>> s_keys =
        new(StringComparer.OrdinalIgnoreCase);

    static OstrakonConfiguration()
    {
        // "File": true, the folder for the log files, or an object with the file settings.
        s_keys["File"] = static (builder, section) =>
        {
            if (section.Value is not { } value)
            {
                builder.ToFile(f => ApplyFileSettings(section, f));
            }
            else if (IsTrue(value))
            {
                builder.ToFile();
            }
            else
            {
                builder.ToFile(f => f.Path = value);
            }
        };

        // "Console": true, or an object with the console settings.
        s_keys["Console"] = static (builder, section) =>
        {
            if (section.Value is null)
            {
                builder.ToConsole(c => ApplyConsoleSettings(section, c));
            }
            else
            {
                builder.ToConsole();
            }
        };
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
        s_keys[key] = (builder, section) =>
        {
            if (section.Value is { } value)
            {
                apply(builder, value);
            }
            else
            {
                SelfLog.Write($"Configuration key '{SectionPath}:{section.Key}' expects a value, not an object, and was ignored.");
            }
        };
    }

    /// <summary>
    /// Registers a configuration key whose value can also be an object with the target's settings. When the key is
    /// present in the <c>Logging:Ostrakon</c> section (and is not <c>false</c>), <paramref name="apply"/> is called
    /// with its section: <see cref="IConfigurationSection.Value"/> holds a plain value, the children an object.
    /// </summary>
    /// <remarks>
    /// Read the settings one by one, without the configuration binder, so the key works with trimming and Native AOT.
    /// </remarks>
    /// <example>
    /// <code>
    /// OstrakonConfiguration.RegisterSection("Webhook", (b, section) =&gt;
    ///     b.ToWebhook(section.Value ?? section["Url"]!, w =&gt; w.Secret = section["Secret"]));
    /// </code>
    /// </example>
    public static void RegisterSection(string key, Action<OstrakonBuilder, IConfigurationSection> apply)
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
            ApplyKey(builder, child);
        }
    }

    /// <summary>
    /// Reads the targets of the section, one group per key, each with the signature of its settings: a reload
    /// replaces the targets of a key only when its signature changes. Without keys, the default file target.
    /// </summary>
    /// <param name="parent">The builder of the application: its services and its options (and so its wrappers).</param>
    /// <param name="section">The content of <c>Logging:Ostrakon</c>, if any.</param>
    /// <param name="enrichers">The enrichers that the keys added.</param>
    internal static IReadOnlyList<ConfiguredTargets> ReadTargets(
        OstrakonBuilder parent,
        IConfiguration? section,
        out IReadOnlyList<Func<IServiceProvider, IOstrakonEnricher>> enrichers)
    {
        var groups = new List<ConfiguredTargets>();
        var added = new List<Func<IServiceProvider, IOstrakonEnricher>>();
        if (section is null || !HasKeys(section))
        {
            var builder = new OstrakonBuilder(parent.Services, parent.Options);
            builder.ToFile();
            groups.Add(new ConfiguredTargets(DefaultSignature, [.. builder.Targets]));
        }
        else
        {
            foreach (var child in Keys(section))
            {
                var builder = new OstrakonBuilder(parent.Services, parent.Options);
                ApplyKey(builder, child);
                if (builder.Targets.Count > 0)
                {
                    groups.Add(new ConfiguredTargets(Signature(child), [.. builder.Targets]));
                }

                added.AddRange(builder.Enrichers);
            }
        }

        enrichers = added;
        return groups;
    }

    /// <summary>The key and every setting under it, sorted: two equal signatures mean the same targets.</summary>
    private static string Signature(IConfigurationSection key)
    {
        var text = new System.Text.StringBuilder();
        void Append(IConfigurationSection section, string path)
        {
            text.Append(path).Append('=').Append(section.Value).Append('\n');
            foreach (var child in section.GetChildren().OrderBy(static c => c.Key, StringComparer.OrdinalIgnoreCase))
            {
                Append(child, path + ":" + child.Key.ToUpperInvariant());
            }
        }

        Append(key, key.Key.ToUpperInvariant());
        return text.ToString();
    }

    private static void ApplyKey(OstrakonBuilder builder, IConfigurationSection child)
    {
        var path = $"{SectionPath}:{child.Key}";
        var value = child.Value;
        if (value is null && !child.GetChildren().Any())
        {
            SelfLog.Write($"Configuration key '{path}' has no value and was ignored.");
            return;
        }

        if (bool.TryParse(value, out var enabled) && !enabled)
        {
            return;
        }

        if (!s_keys.TryGetValue(child.Key, out var apply)
            && !(TryLoadTargetPackage(child.Key) && s_keys.TryGetValue(child.Key, out apply)))
        {
            SelfLog.Write($"Configuration key '{path}' is unknown and was ignored. Is the target's package installed and registered?");
            return;
        }

        try
        {
            apply(builder, child);
        }
        catch (Exception ex)
        {
            SelfLog.Write($"Configuration key '{path}' could not be applied.", ex);
        }
    }

    /// <summary>
    /// Loads the official target package of a key, <c>Mafesoft.Logging.Ostrakon.{key}</c>, if the application
    /// references it: the package registers its key in a module initializer. This lets <c>AddOstrakon()</c>
    /// turn on a target from configuration alone, without code that touches the package.
    /// </summary>
    /// <remarks>
    /// With Native AOT or trimming the assembly may not be loadable by name: register the key in code instead
    /// (any call into the package, such as <c>ToOpenTelemetry</c>, or <see cref="RegisterKey"/>).
    /// </remarks>
    private static bool TryLoadTargetPackage(string key)
    {
        if (key.Length == 0 || !key.All(char.IsAsciiLetterOrDigit))
        {
            return false;
        }

        try
        {
            var assembly = Assembly.Load(new AssemblyName(PackagePrefix + key));
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException or NotSupportedException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static IEnumerable<IConfigurationSection> Keys(IConfiguration section)
        => section.GetChildren().Where(static c => !string.Equals(c.Key, LogLevelKey, StringComparison.OrdinalIgnoreCase));

    private static bool IsTrue(string value) => bool.TryParse(value, out var result) && result;

    // Settings are read one by one instead of with the configuration binder, which needs reflection.
    // A setting with an unknown name or an invalid value is reported and the default is kept.
    private static void ApplyFileSettings(IConfigurationSection section, FileTargetOptions options)
    {
        foreach (var setting in section.GetChildren())
        {
            var value = setting.Value;
            switch (setting.Key.ToUpperInvariant())
            {
                case "PATH" when !string.IsNullOrWhiteSpace(value):
                    options.Path = value;
                    continue;
                case "FILENAME" when !string.IsNullOrWhiteSpace(value):
                    options.FileName = value;
                    continue;
                case "FILEEXTENSION" when !string.IsNullOrWhiteSpace(value):
                    options.FileExtension = value;
                    continue;
                case "RETAINDAYS" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days):
                    options.RetainDays = days;
                    continue;
                case "MAXFILESIZEBYTES" when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes):
                    options.MaxFileSizeBytes = bytes;
                    continue;
                case "SPLITBYLEVEL" when bool.TryParse(value, out var split):
                    options.SplitByLevel = split;
                    continue;
                case "FORMATTER" when TryGetFormatter(value, out var formatter):
                    options.Formatter = formatter;
                    continue;
            }

            ReportInvalidSetting(section, setting);
        }
    }

    private static void ApplyConsoleSettings(IConfigurationSection section, ConsoleTargetOptions options)
    {
        foreach (var setting in section.GetChildren())
        {
            if (string.Equals(setting.Key, "Formatter", StringComparison.OrdinalIgnoreCase)
                && TryGetFormatter(setting.Value, out var formatter))
            {
                options.Formatter = formatter;
                continue;
            }

            ReportInvalidSetting(section, setting);
        }
    }

    /// <summary>The built-in formatters by name: <c>JsonLines</c>, <c>JsonIndented</c> or <c>PlainText</c>, case ignored.</summary>
    private static bool TryGetFormatter(string? name, out IOstrakonFormatter formatter)
    {
        if (string.Equals(name, nameof(OstrakonFormatters.JsonLines), StringComparison.OrdinalIgnoreCase))
        {
            formatter = OstrakonFormatters.JsonLines;
            return true;
        }

        if (string.Equals(name, nameof(OstrakonFormatters.JsonIndented), StringComparison.OrdinalIgnoreCase))
        {
            formatter = OstrakonFormatters.JsonIndented;
            return true;
        }

        if (string.Equals(name, nameof(OstrakonFormatters.PlainText), StringComparison.OrdinalIgnoreCase))
        {
            formatter = OstrakonFormatters.PlainText;
            return true;
        }

        formatter = null!;
        return false;
    }

    // The full path, Logging:Ostrakon:File:RetainDays: the section of the provider may come with a shorter one.
    private static void ReportInvalidSetting(IConfigurationSection target, IConfigurationSection setting)
        => SelfLog.Write($"Configuration key '{SectionPath}:{target.Key}:{setting.Key}' has an unknown name or an invalid value '{setting.Value}' and was ignored; the default is kept.");
}
