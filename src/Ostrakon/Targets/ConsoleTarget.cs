using System.Globalization;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>Optional settings of the console target.</summary>
public sealed class ConsoleTargetOptions
{
    /// <summary>The text format. Default: <see cref="OstrakonFormatters.PlainText"/>.</summary>
    public IOstrakonFormatter Formatter { get; set; } = OstrakonFormatters.PlainText;
}

/// <summary>Writes entries to the standard output, one batch at a time.</summary>
public sealed class ConsoleTarget : IOstrakonTarget
{
    private readonly ConsoleTargetOptions _options;

    /// <summary>Creates a console target.</summary>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    public ConsoleTarget(ConsoleTargetOptions? options = null) => _options = options ?? new ConsoleTargetOptions();

    /// <inheritdoc />
    public async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        foreach (var entry in batch)
        {
            _options.Formatter.Format(entry, text);
            await text.WriteLineAsync();
        }

        // One write per batch, so lines from other threads are not interleaved with it.
        await Console.Out.WriteAsync(text.ToString().AsMemory(), ct).ConfigureAwait(false);
        await Console.Out.FlushAsync(ct).ConfigureAwait(false);
    }
}
