using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>The <c>To...()</c> methods of the targets included in the core package.</summary>
public static class TargetBuilderExtensions
{
    /// <summary>
    /// Writes to JSON Lines files in <c>logs</c>, rolled daily or at 10 MB and kept for 7 days.
    /// </summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="configure">Optional settings, e.g. <c>f =&gt; { f.Path = "D:/logs"; f.RetainDays = 30; }</c>.</param>
    /// <param name="minLevel">Only entries at this level or above are written to the files.</param>
    public static OstrakonBuilder ToFile(
        this OstrakonBuilder builder,
        Action<FileTargetOptions>? configure = null,
        LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new FileTargetOptions();
        configure?.Invoke(options);
        return builder.To(
            sp => new FileTarget(options, sp.GetService<IHostEnvironment>()?.ApplicationName),
            minLevel);
    }

    /// <summary>Writes readable single-line entries to the standard output.</summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="configure">Optional settings, e.g. <c>c =&gt; c.Formatter = OstrakonFormatters.JsonLines</c>.</param>
    /// <param name="minLevel">Only entries at this level or above are written to the console.</param>
    public static OstrakonBuilder ToConsole(
        this OstrakonBuilder builder,
        Action<ConsoleTargetOptions>? configure = null,
        LogLevel minLevel = LogLevel.Trace)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new ConsoleTargetOptions();
        configure?.Invoke(options);
        return builder.To(new ConsoleTarget(options), minLevel);
    }
}
