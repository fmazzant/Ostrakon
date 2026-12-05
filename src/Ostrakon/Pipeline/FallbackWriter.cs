using System.Globalization;
using System.Text;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Writes batches that a target could not write to JSON Lines files, one per target and day,
/// so that no entry is lost when a remote destination does not answer.
/// </summary>
internal sealed class FallbackWriter(string directory)
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private readonly Lock _lock = new();

    public string Directory { get; } = directory;

    public void Write(string targetName, IReadOnlyList<LogEntry> batch)
    {
        if (batch.Count == 0)
        {
            return;
        }

        try
        {
            using var text = new StringWriter(CultureInfo.InvariantCulture);
            foreach (var entry in batch)
            {
                OstrakonFormatters.JsonLines.Format(entry, text);
                text.Write('\n');
            }

            var path = Path.Combine(Directory, $"{OstrakonPaths.SafeFileName(targetName)}-{DateTime.Now:yyyyMMdd}.jsonl");

            // Rare path: the file is opened for each batch, so nothing stays open between failures.
            lock (_lock)
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.AppendAllText(path, text.ToString(), s_utf8);
            }
        }
        catch (Exception ex)
        {
            SelfLog.Write($"{batch.Count} entries of target '{targetName}' could not be written to the fallback file and were lost.", ex);
        }
    }
}
