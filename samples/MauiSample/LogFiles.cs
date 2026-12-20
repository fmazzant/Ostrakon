using Mafesoft.Logging.Ostrakon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MauiSample;

/// <summary>Flushes Ostrakon and reads back the log files, so the sample can show what was written.</summary>
public sealed class LogFiles(string folder)
{
	public string Folder { get; } = folder;

	/// <summary>
	/// Writes pending entries now, before the page reads the files. When the app goes to the background,
	/// UseMauiDefaults() does the same on its own.
	/// </summary>
	public static async Task FlushAsync(TimeSpan timeout)
	{
		var services = IPlatformApplication.Current?.Services;
		if (services is null)
		{
			return;
		}

		using var cts = new CancellationTokenSource(timeout);
		foreach (var provider in services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>())
		{
			await provider.FlushAsync(cts.Token);
		}
	}

	/// <summary>
	/// The entries waiting in the offline buffer of ToHttp, in buffer/HttpTarget.jsonl: those the endpoint has not
	/// received yet. They are sent when it answers again.
	/// </summary>
	public int BufferedEntries()
	{
		var buffer = Path.Combine(Folder, "buffer", "HttpTarget.jsonl");
		return File.Exists(buffer) ? File.ReadAllLines(buffer).Length : 0;
	}

	/// <summary>The last lines of the most recent log file, newest last.</summary>
	public async Task<(string? File, IReadOnlyList<string> Lines)> ReadLatestAsync(int maxLines)
	{
		if (!Directory.Exists(Folder))
		{
			return (null, []);
		}

		var latest = new DirectoryInfo(Folder)
			.EnumerateFiles("maui-sample-*.jsonl")
			.OrderByDescending(f => f.LastWriteTimeUtc)
			.FirstOrDefault();
		if (latest is null)
		{
			return (null, []);
		}

		// Shared read: Ostrakon keeps the file open for writing.
		using var reader = new StreamReader(new FileStream(
			latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
		var lines = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
		return (latest.Name, lines.TakeLast(maxLines).ToArray());
	}
}
