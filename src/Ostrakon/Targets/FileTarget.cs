using System.Globalization;
using System.Text;
using Mafesoft.Logging.Ostrakon.Enrichers;
using Mafesoft.Logging.Ostrakon.Pipeline;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Writes entries to text files, one per day (local time), rolling over to a new file
/// when the size limit is reached and deleting files older than the retention period.
/// </summary>
/// <remarks>
/// File names: <c>{app}-{yyyyMMdd}.jsonl</c>, then <c>{app}-{yyyyMMdd}_001.jsonl</c> and so on.
/// Files are shared for reading, so they can be followed while the application runs.
/// </remarks>
public sealed class FileTarget : OstrakonTarget
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly FileTargetOptions _options;
    private readonly string _directory;
    private readonly string _prefix;
    private readonly string _extension;
    private readonly StringWriter _line = new(CultureInfo.InvariantCulture);

    private StreamWriter? _writer;
    private string? _currentPath;
    private DateTime _currentDate;
    private int _currentIndex;
    private long _currentSize;

    /// <summary>Creates a file target.</summary>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    public FileTarget(FileTargetOptions? options = null)
        : this(options, applicationName: null)
    {
    }

    internal FileTarget(FileTargetOptions? options, string? applicationName)
    {
        _options = options ?? new FileTargetOptions();
        _directory = OstrakonPaths.Resolve(_options.Path);
        _prefix = OstrakonPaths.SafeFileName(
            _options.FileName ?? applicationName ?? ApplicationEnricher.ApplicationName(null) ?? "app");
        _extension = NormalizeExtension(_options.FileExtension)
            ?? (ReferenceEquals(_options.Formatter, OstrakonFormatters.JsonLines) ? ".jsonl" : ".log");
    }

    /// <summary>The full path of the folder the files are written to.</summary>
    public string Directory => _directory;

    /// <inheritdoc />
    public override ValueTask InitializeAsync(CancellationToken ct)
    {
        System.IO.Directory.CreateDirectory(_directory);
        DeleteExpiredFiles();
        return default;
    }

    /// <inheritdoc />
    public override async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        ReopenIfChangedOutside();

        foreach (var entry in batch)
        {
            var text = _line.GetStringBuilder().Clear();
            _options.Formatter.Format(entry, _line);
            text.Append('\n');

            var line = text.ToString();
            var size = s_utf8.GetByteCount(line);

            var writer = GetWriter(entry.Timestamp.ToLocalTime().DateTime.Date, size);
            await writer.WriteAsync(line.AsMemory(), ct).ConfigureAwait(false);
            _currentSize += size;
        }

        if (_writer is not null)
        {
            await _writer.FlushAsync(ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async ValueTask FlushAsync(CancellationToken ct)
    {
        if (_writer is not null)
        {
            await _writer.FlushAsync(ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        if (_writer is not null)
        {
            await _writer.DisposeAsync().ConfigureAwait(false);
            _writer = null;
        }

        await _line.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private StreamWriter GetWriter(DateTime date, int incomingSize)
    {
        if (_writer is null)
        {
            Open(date, 0);
        }
        else if (date > _currentDate)
        {
            // A new day. Older dates (entries logged just before midnight) stay in the current file.
            Open(date, 0);
            DeleteExpiredFiles();
        }
        else if (_options.MaxFileSizeBytes > 0 && _currentSize > 0 && _currentSize + incomingSize > _options.MaxFileSizeBytes)
        {
            Open(_currentDate, _currentIndex + 1);
        }

        return _writer!;
    }

    /// <summary>
    /// Reopens the current file when another process emptied, shortened or deleted it, e.g. an editor
    /// or a cleanup tool. The stream keeps its own write position, so writing on would fill the gap
    /// up to that position with NUL bytes, or go to a file that no longer has a name.
    /// </summary>
    /// <remarks>Called between batches, when everything written so far has been flushed.</remarks>
    private void ReopenIfChangedOutside()
    {
        if (_writer?.BaseStream is not FileStream stream || _currentPath is null)
        {
            return;
        }

        if (!File.Exists(_currentPath) || stream.Length < stream.Position)
        {
            Open(_currentDate, _currentIndex);
        }
    }

    private void Open(DateTime date, int index)
    {
        _writer?.Dispose();
        _writer = null;

        System.IO.Directory.CreateDirectory(_directory);

        // Skip files of the same day that are already full, e.g. after a restart.
        while (true)
        {
            var path = PathFor(date, index);
            var existing = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (_options.MaxFileSizeBytes > 0 && existing >= _options.MaxFileSizeBytes)
            {
                index++;
                continue;
            }

            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            _writer = new StreamWriter(stream, s_utf8);
            _currentPath = path;
            _currentDate = date;
            _currentIndex = index;
            _currentSize = existing;
            return;
        }
    }

    private string PathFor(DateTime date, int index)
    {
        var day = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var name = index == 0
            ? $"{_prefix}-{day}{_extension}"
            : $"{_prefix}-{day}_{index.ToString("000", CultureInfo.InvariantCulture)}{_extension}";
        return System.IO.Path.Combine(_directory, name);
    }

    private void DeleteExpiredFiles()
    {
        if (_options.RetainDays <= 0 || !System.IO.Directory.Exists(_directory))
        {
            return;
        }

        var cutoff = DateTime.Now.AddDays(-_options.RetainDays);
        foreach (var file in System.IO.Directory.EnumerateFiles(_directory, $"{_prefix}-*{_extension}"))
        {
            try
            {
                if (!string.Equals(file, _currentPath, StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Could not delete the expired log file '{file}'.", ex);
            }
        }
    }

    private static string? NormalizeExtension(string? extension)
        => string.IsNullOrWhiteSpace(extension) ? null : extension.StartsWith('.') ? extension : "." + extension;
}
