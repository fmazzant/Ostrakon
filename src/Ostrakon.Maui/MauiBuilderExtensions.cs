using Mafesoft.Logging.Ostrakon.Maui;
using Microsoft.Maui.Storage;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>The <c>UseMauiDefaults()</c> method, for .NET MAUI apps on Android and iOS.</summary>
public static class MauiBuilderExtensions
{
    /// <summary>
    /// Sets Ostrakon up for a mobile app: the fallback files and the self-log in the app data folder, an offline buffer
    /// on disk for the remote targets, a flush when the app goes to the background, and the device properties on
    /// every entry.
    /// </summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="configure">Optional settings, e.g. <c>m =&gt; m.MaxBufferBytes = 1024 * 1024</c>.</param>
    /// <example>
    /// <code>
    /// builder.Logging.AddOstrakon(o =&gt; o
    ///     .UseMauiDefaults()
    ///     .ToHttp("https://logs.example.com/ingest"));
    /// </code>
    /// </example>
    public static OstrakonBuilder UseMauiDefaults(this OstrakonBuilder builder, Action<MauiDefaultsOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new MauiDefaultsOptions();
        configure?.Invoke(options);
        return UseMauiDefaults(builder, options, options.FlushOnBackground);
    }

    /// <summary>The folder of Ostrakon's files on the device: <c>logs</c> in <c>FileSystem.AppDataDirectory</c>.</summary>
    /// <remarks>The file target writes there with <c>ToFile(f =&gt; f.Path = MauiBuilderExtensions.DefaultLogFolder)</c>.</remarks>
    public static string DefaultLogFolder => Path.Combine(FileSystem.AppDataDirectory, "logs");

    internal static OstrakonBuilder UseMauiDefaults(OstrakonBuilder builder, MauiDefaultsOptions options, bool hookWindows)
    {
        // On Android and iOS the application folder is read-only: everything goes to the app data folder.
        var folder = options.LogFolder ?? DefaultLogFolder;
        builder.Configure(x => x.FallbackPath = Path.Combine(folder, "fallback"));

        if (options.OfflineBuffer)
        {
            var bufferFolder = Path.Combine(folder, "buffer");
            builder.WrapTargets((target, _) => target is FileTarget or ConsoleTarget
                ? target
                : new OfflineBufferTarget(target, bufferFolder, options.MaxBufferBytes, options.RetryInterval));
        }

        if (options.DeviceProperties)
        {
            builder.Enrich(DeviceEnricher.FromDevice());
        }

        if (hookWindows)
        {
            MauiLifecycle.Register(options.FlushTimeout);
        }

        return builder;
    }
}
