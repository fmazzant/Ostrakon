namespace Mafesoft.Logging.Ostrakon;

/// <summary>Settings of <c>UseMauiDefaults()</c>. The defaults suit most apps.</summary>
public sealed class MauiDefaultsOptions
{
    /// <summary>
    /// The folder of Ostrakon's files on the device: the fallback files and the self-log go to <c>fallback</c>,
    /// the offline buffer to <c>buffer</c>. Default: <c>logs</c> in <c>FileSystem.AppDataDirectory</c>.
    /// </summary>
    public string? LogFolder { get; set; }

    /// <summary>
    /// Keeps the batches of the remote targets (every target but the file and console ones) on disk while they
    /// cannot be sent, and sends them when the endpoint answers again. Default: <see langword="true"/>.
    /// </summary>
    public bool OfflineBuffer { get; set; } = true;

    /// <summary>
    /// The most the offline buffer of one target keeps on disk. Beyond it the oldest Trace and Debug entries are
    /// dropped first, then Information, then the oldest of the others. Default: 5 MB.
    /// </summary>
    public long MaxBufferBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>
    /// After a failed send, how long the buffer waits before it tries again; meanwhile new batches go straight to disk.
    /// A flush, such as the one when the app goes to the background, always tries. Default: 30 seconds.
    /// </summary>
    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Flushes the logs when a window of the app is stopped (the app goes to the background) or destroyed.
    /// Default: <see langword="true"/>.
    /// </summary>
    public bool FlushOnBackground { get; set; } = true;

    /// <summary>How long the flush when the app goes to the background may take. Default: 2 seconds.</summary>
    public TimeSpan FlushTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Adds <c>AppVersion</c>, <c>Platform</c>, <c>OsVersion</c>, <c>DeviceModel</c> and an anonymous
    /// <c>SessionId</c>, new at every launch, to every entry. No personal data, such as the device name.
    /// Default: <see langword="true"/>.
    /// </summary>
    public bool DeviceProperties { get; set; } = true;
}
