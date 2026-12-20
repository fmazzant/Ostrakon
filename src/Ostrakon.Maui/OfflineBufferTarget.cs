using System.Text;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Maui;

/// <summary>
/// Wraps a remote target and keeps its batches on disk while they cannot be sent: a phone is offline often, and an
/// app can be killed at any time. What is on disk is sent, oldest first, when the target answers again, also at the
/// next launch.
/// </summary>
/// <remarks>
/// <para>
/// With nothing on disk a batch is sent straight away. When the send fails, the batch goes to the buffer file,
/// <c>{folder}/{TargetType}.jsonl</c>, one JSON line per entry, and the target is not tried again for
/// <c>RetryInterval</c>: meanwhile new batches go to disk behind the others. A flush always tries.
/// </para>
/// <para>
/// A failed send is not an error for Ostrakon, so the batch gets no retries and no fallback file: the buffer is the
/// fallback. Only a buffer that cannot be written throws. Beyond <c>MaxBufferBytes</c> the oldest Trace and Debug
/// entries are dropped first, then Information, then the oldest of the others.
/// </para>
/// </remarks>
internal sealed class OfflineBufferTarget : OstrakonTarget
{
    private const int SendBatchSize = 100;

    private static readonly Lock s_claimsLock = new();
    private static readonly HashSet<string> s_claims = new(StringComparer.OrdinalIgnoreCase);
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly long _maxBytes;
    private readonly TimeSpan _retryInterval;
    private readonly TimeProvider _time;
    private bool _innerInitialized;
    private bool _released;
    private long _retryAfter;

    public OfflineBufferTarget(IOstrakonTarget inner, string folder, long maxBytes, TimeSpan retryInterval, TimeProvider? time = null)
    {
        Inner = inner;
        _maxBytes = Math.Max(1024, maxBytes);
        _retryInterval = retryInterval;
        _time = time ?? TimeProvider.System;
        Path = Claim(folder, inner.GetType().Name);
    }

    /// <summary>The target the batches are sent to.</summary>
    public IOstrakonTarget Inner { get; }

    /// <summary>The buffer file: <c>{TargetType}.jsonl</c>, or <c>{TargetType}-2.jsonl</c> for a second target of the same type.</summary>
    public string Path { get; }

    /// <summary>Entries dropped because the buffer was full, since the target was created.</summary>
    public long Dropped { get; private set; }

    /// <summary>Whether entries are waiting on disk.</summary>
    public bool HasPending => File.Exists(Path) && new FileInfo(Path).Length > 0;

    public override async ValueTask InitializeAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        try
        {
            await InitializeInnerAsync(ct).ConfigureAwait(false);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Offline at startup is normal for an app: it is retried before the next send.
            OnSendFailed();
        }
    }

    public override async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        if (batch.Count == 0)
        {
            return;
        }

        if (!HasPending && CanTry)
        {
            try
            {
                await SendAsync(batch, ct).ConfigureAwait(false);
                return;
            }
            catch (Exception)
            {
                OnSendFailed();
            }
        }

        Append(batch);
        if (CanTry)
        {
            await SendPendingAsync(ct).ConfigureAwait(false);
        }
    }

    public override async ValueTask FlushAsync(CancellationToken ct)
    {
        await SendPendingAsync(ct).ConfigureAwait(false);
        if (_innerInitialized && Inner is OstrakonTarget withFlush)
        {
            await withFlush.FlushAsync(ct).ConfigureAwait(false);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        Release();
        switch (Inner)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    private bool CanTry => _time.GetTimestamp() >= _retryAfter;

    private void OnSendFailed()
        => _retryAfter = _time.GetTimestamp() + (long)(_retryInterval.TotalSeconds * _time.TimestampFrequency);

    private async ValueTask InitializeInnerAsync(CancellationToken ct)
    {
        if (!_innerInitialized)
        {
            if (Inner is OstrakonTarget withSetup)
            {
                await withSetup.InitializeAsync(ct).ConfigureAwait(false);
            }

            _innerInitialized = true;
        }
    }

    private async ValueTask SendAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        await InitializeInnerAsync(ct).ConfigureAwait(false);
        await Inner.WriteAsync(batch, ct).ConfigureAwait(false);
        _retryAfter = 0;
    }

    /// <summary>Sends what is on disk, oldest first, in batches; stops at the first failure and keeps the rest.</summary>
    private async Task SendPendingAsync(CancellationToken ct)
    {
        if (!HasPending)
        {
            return;
        }

        var lines = File.ReadAllLines(Path, s_utf8);
        var sent = 0;
        try
        {
            while (sent < lines.Length)
            {
                var count = Math.Min(SendBatchSize, lines.Length - sent);
                var entries = new List<LogEntry>(count);
                for (var i = sent; i < sent + count; i++)
                {
                    // A line that does not read back (a write cut short when the app was killed) is skipped.
                    if (LogEntryJson.TryRead(lines[i]) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }

                if (entries.Count > 0)
                {
                    await SendAsync(entries, ct).ConfigureAwait(false);
                }

                sent += count;
            }
        }
        catch (Exception)
        {
            OnSendFailed();
        }

        if (sent == lines.Length)
        {
            File.Delete(Path);
        }
        else if (sent > 0)
        {
            Replace(lines.AsSpan(sent));
        }
    }

    private void Append(IReadOnlyList<LogEntry> batch)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        using (var writer = new StreamWriter(new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.Read), s_utf8))
        {
            foreach (var entry in batch)
            {
                writer.Write(LogEntryJson.Write(entry));
                writer.Write('\n');
            }
        }

        if (new FileInfo(Path).Length > _maxBytes)
        {
            Trim();
        }
    }

    /// <summary>
    /// Brings the buffer down to 80% of its size limit, so the next batches do not trim it again at once: the oldest
    /// Trace and Debug entries go first, then Information, then the oldest of the others.
    /// </summary>
    private void Trim()
    {
        var lines = File.ReadAllLines(Path, s_utf8);
        var sizes = lines.Select(l => (long)s_utf8.GetByteCount(l) + 1).ToArray();
        var levels = lines.Select(LogEntryJson.TryReadLevel).ToArray();
        var keep = Enumerable.Repeat(true, lines.Length).ToArray();
        var total = sizes.Sum();
        var limit = _maxBytes / 10 * 8;

        foreach (var drops in new Func<LogLevel?, bool>[]
        {
            static l => l is null or LogLevel.Trace or LogLevel.Debug,
            static l => l is LogLevel.Information,
            static _ => true,
        })
        {
            for (var i = 0; i < lines.Length && total > limit; i++)
            {
                if (keep[i] && drops(levels[i]))
                {
                    keep[i] = false;
                    total -= sizes[i];
                    Dropped++;
                }
            }
        }

        Replace(lines.Where((_, i) => keep[i]).ToArray());
    }

    /// <summary>Rewrites the buffer through a temporary file, so a kill in the middle leaves the old one whole.</summary>
    private void Replace(ReadOnlySpan<string> lines)
    {
        var temporary = Path + ".tmp";
        using (var writer = new StreamWriter(temporary, append: false, s_utf8))
        {
            foreach (var line in lines)
            {
                writer.Write(line);
                writer.Write('\n');
            }
        }

        File.Move(temporary, Path, overwrite: true);
    }

    /// <summary>The first free file name for a target type in the folder, among the targets alive in the process.</summary>
    private static string Claim(string folder, string name)
    {
        lock (s_claimsLock)
        {
            for (var index = 1; ; index++)
            {
                var path = System.IO.Path.Combine(folder, index == 1 ? $"{name}.jsonl" : $"{name}-{index}.jsonl");
                if (s_claims.Add(path))
                {
                    return path;
                }
            }
        }
    }

    private void Release()
    {
        lock (s_claimsLock)
        {
            if (!_released)
            {
                s_claims.Remove(Path);
                _released = true;
            }
        }
    }
}
