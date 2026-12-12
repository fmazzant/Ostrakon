using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mafesoft.Logging.Ostrakon.Enrichers;
using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Writes entries to text files, one per day (local time), rolling over to a new file
/// when the size limit is reached and deleting files older than the retention period.
/// </summary>
/// <remarks>
/// File names: <c>{app}-{yyyyMMdd}.jsonl</c>, then <c>{app}-{yyyyMMdd}_001.jsonl</c> and so on.
/// With <see cref="FileTargetOptions.SplitByLevel"/>: <c>{app}-{yyyyMMdd}-error.jsonl</c>,
/// <c>-warning.jsonl</c> and <c>-info.jsonl</c>, each rolled on its own.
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

    // One file for every level, or one per group of levels: error, warning, info.
    private readonly LogFile[] _files;

    // The names this target gives to its files (see PathFor): the retention deletes only these.
    private readonly Regex _ownFileName;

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
            ?? (ReferenceEquals(_options.Formatter, OstrakonFormatters.JsonLines) ? ".jsonl"
                : ReferenceEquals(_options.Formatter, OstrakonFormatters.JsonIndented) ? ".json"
                : ".log");
        _files = _options.SplitByLevel
            ? [new LogFile(this, "-error"), new LogFile(this, "-warning"), new LogFile(this, "-info")]
            : [new LogFile(this, "")];
        _ownFileName = OwnFileName(_prefix, _extension);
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
        foreach (var file in _files)
        {
            file.ReopenIfChangedOutside();
        }

        foreach (var entry in batch)
        {
            var text = _line.GetStringBuilder().Clear();
            _options.Formatter.Format(entry, _line);
            text.Append('\n');

            var line = text.ToString();
            var date = entry.Timestamp.ToLocalTime().DateTime.Date;
            FileFor(entry.Level).Write(line, s_utf8.GetByteCount(line), date);
        }

        await FlushAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask FlushAsync(CancellationToken ct)
    {
        foreach (var file in _files)
        {
            await file.FlushAsync(ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        foreach (var file in _files)
        {
            await file.DisposeAsync().ConfigureAwait(false);
        }

        await _line.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private LogFile FileFor(LogLevel level)
    {
        if (_files.Length == 1)
        {
            return _files[0];
        }

        return level switch
        {
            >= LogLevel.Error => _files[0],
            LogLevel.Warning => _files[1],
            _ => _files[2],
        };
    }

    private string PathFor(string suffix, DateTime date, int index)
    {
        var day = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var name = index == 0
            ? $"{_prefix}-{day}{suffix}{_extension}"
            : $"{_prefix}-{day}{suffix}_{index.ToString("000", CultureInfo.InvariantCulture)}{_extension}";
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
                // The pattern also matches the files of another target whose name starts with this prefix and a dash
                // (e.g. "app-audit-20261201.log" for "app"): only the names this target writes are deleted.
                if (_ownFileName.IsMatch(System.IO.Path.GetFileName(file))
                    && !IsOpen(file)
                    && File.GetLastWriteTime(file) < cutoff)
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

    /// <summary>
    /// The names of the files of a target (see <see cref="PathFor"/>): <c>{prefix}-{yyyyMMdd}{suffix}[_NNN]{extension}</c>,
    /// where the suffix is empty or the level of <see cref="FileTargetOptions.SplitByLevel"/>. Both forms are matched,
    /// so the files written before <see cref="FileTargetOptions.SplitByLevel"/> changed still expire.
    /// </summary>
    internal static Regex OwnFileName(string prefix, string extension)
        => new(
            "^" + Regex.Escape(prefix) + @"-[0-9]{8}(-error|-warning|-info)?(_[0-9]{3,})?" + Regex.Escape(extension) + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private bool IsOpen(string path)
    {
        foreach (var file in _files)
        {
            if (string.Equals(path, file.CurrentPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? NormalizeExtension(string? extension)
        => string.IsNullOrWhiteSpace(extension) ? null : extension.StartsWith('.') ? extension : "." + extension;

    /// <summary>One file being written, e.g. today's error file, with its rolling state.</summary>
    private sealed class LogFile(FileTarget owner, string suffix) : IAsyncDisposable
    {
        private StreamWriter? _writer;
        private DateTime _currentDate;
        private int _currentIndex;
        private long _currentSize;

        public string? CurrentPath { get; private set; }

        public void Write(string line, int size, DateTime date)
        {
            GetWriter(date, size).Write(line);
            _currentSize += size;
        }

        public async ValueTask FlushAsync(CancellationToken ct)
        {
            if (_writer is not null)
            {
                await _writer.FlushAsync(ct).ConfigureAwait(false);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_writer is not null)
            {
                await _writer.DisposeAsync().ConfigureAwait(false);
                _writer = null;
            }
        }

        /// <summary>
        /// Reopens the file when another process emptied, shortened or deleted it, e.g. an editor
        /// or a cleanup tool. The stream keeps its own write position, so writing on would fill the gap
        /// up to that position with NUL bytes, or go to a file that no longer has a name.
        /// </summary>
        /// <remarks>Called between batches, when everything written so far has been flushed.</remarks>
        public void ReopenIfChangedOutside()
        {
            if (_writer?.BaseStream is not FileStream stream || CurrentPath is null)
            {
                return;
            }

            if (!File.Exists(CurrentPath) || stream.Length < stream.Position)
            {
                Open(_currentDate, _currentIndex);
            }
        }

        private StreamWriter GetWriter(DateTime date, int incomingSize)
        {
            var maxSize = owner._options.MaxFileSizeBytes;
            if (_writer is null)
            {
                Open(date, 0);
            }
            else if (date > _currentDate)
            {
                // A new day. Older dates (entries logged just before midnight) stay in the current file.
                Open(date, 0);
                owner.DeleteExpiredFiles();
            }
            else if (maxSize > 0 && _currentSize > 0 && _currentSize + incomingSize > maxSize)
            {
                Open(_currentDate, _currentIndex + 1);
            }

            return _writer!;
        }

        private void Open(DateTime date, int index)
        {
            _writer?.Dispose();
            _writer = null;

            System.IO.Directory.CreateDirectory(owner._directory);

            // Skip files of the same day that are already full, e.g. after a restart.
            var maxSize = owner._options.MaxFileSizeBytes;
            while (true)
            {
                var path = owner.PathFor(suffix, date, index);
                var existing = File.Exists(path) ? new FileInfo(path).Length : 0;
                if (maxSize > 0 && existing >= maxSize)
                {
                    index++;
                    continue;
                }

                var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                _writer = new StreamWriter(stream, s_utf8);
                CurrentPath = path;
                _currentDate = date;
                _currentIndex = index;
                _currentSize = existing;
                return;
            }
        }
    }
}
