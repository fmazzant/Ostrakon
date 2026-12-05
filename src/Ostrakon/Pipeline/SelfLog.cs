using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Ostrakon's own errors. They go to <see cref="Debug"/> and to a text file in the fallback folder,
/// never through the logging pipeline, so they cannot cause a logging loop.
/// </summary>
internal static class SelfLog
{
    private static readonly Lock s_lock = new();
    private static volatile string? s_directory;

    /// <summary>The folder for the self-log file; set by the pipeline from <see cref="OstrakonOptions.FallbackPath"/>.</summary>
    public static string? Directory
    {
        get => s_directory;
        set => s_directory = value;
    }

    public static void Write(string message, Exception? exception = null)
    {
        var text = new StringBuilder()
            .Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append(" [Ostrakon] ")
            .Append(message);
        if (exception is not null)
        {
            text.AppendLine().Append(exception);
        }

        var line = text.ToString();
        Debug.WriteLine(line);

        var directory = s_directory;
        if (directory is null)
        {
            return;
        }

        try
        {
            var path = Path.Combine(directory, $"ostrakon-selflog-{DateTime.Now:yyyyMMdd}.txt");
            lock (s_lock)
            {
                System.IO.Directory.CreateDirectory(directory);
                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Ostrakon] Could not write the self-log file: {ex.Message}");
        }
    }
}
