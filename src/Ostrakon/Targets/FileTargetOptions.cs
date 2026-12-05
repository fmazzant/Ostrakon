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

    /// <summary>The file extension. Default: <c>.jsonl</c> for JSON Lines, <c>.json</c> for indented JSON, <c>.log</c> for other formats.</summary>
    public string? FileExtension { get; set; }

    /// <summary>Files older than this many days are deleted. Zero or less keeps every file. Default: 7.</summary>
    public int RetainDays { get; set; } = 7;

    /// <summary>A new file is started when the current one would exceed this size. Zero or less: no limit. Default: 10 MB.</summary>
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>
    /// Writes a separate file for each group of levels: <c>{app}-{yyyyMMdd}-error</c> (Error and Critical),
    /// <c>-warning</c> (Warning) and <c>-info</c> (Information, Debug and Trace). Each file is rolled and
    /// retained on its own. Default: <see langword="false"/>, one file for every level.
    /// </summary>
    public bool SplitByLevel { get; set; }

    /// <summary>
    /// The text format. Default: <see cref="OstrakonFormatters.JsonLines"/>; also <see cref="OstrakonFormatters.JsonIndented"/>
    /// and <see cref="OstrakonFormatters.PlainText"/>.
    /// </summary>
    public IOstrakonFormatter Formatter { get; set; } = OstrakonFormatters.JsonLines;
}
