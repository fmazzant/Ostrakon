using Mafesoft.Logging.Ostrakon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MauiSample;

/// <summary>Flushes Ostrakon and reads back the log files, so the sample can show what was written.</summary>
public sealed class LogFiles(string folder)
{
	public string Folder { get; } = folder;

	/// <summary>
	/// Writes pending entries now. Mobile apps can be suspended or killed without warning, so the
	/// app flushes when it goes to the background (see App.xaml.cs).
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
