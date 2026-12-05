namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Optional settings of the file target. Defaults: JSON Lines files in <c>logs</c>,
/// named <c>{app}-{yyyyMMdd}.jsonl</c>, rolled daily or at 10 MB, kept for 7 days.
/// </summary>
public sealed class FileTargetOptions
{
    /// <summary>
    /// The folder of the log files. Relative paths are resolved against the application's
    /// base directory. Default: <c>logs</c>.
    /// </summary>
    public string Path { get; set; } = "logs";

    /// <summary>The first part of the file names. Default: the application name.</summary>
    public string? FileName { get; set; }

    /// <summary>The file extension. Default: <c>.jsonl</c> for JSON Lines, <c>.log</c> for other formats.</summary>
    public string? FileExtension { get; set; }

    /// <summary>Files older than this many days are deleted. Zero or less keeps every file. Default: 7.</summary>
    public int RetainDays { get; set; } = 7;

    /// <summary>A new file is started when the current one would exceed this size. Zero or less: no limit. Default: 10 MB.</summary>
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>The text format. Default: <see cref="OstrakonFormatters.JsonLines"/>.</summary>
    public IOstrakonFormatter Formatter { get; set; } = OstrakonFormatters.JsonLines;
}
