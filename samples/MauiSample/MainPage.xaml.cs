using Microsoft.Extensions.Logging;

namespace MauiSample;

public partial class MainPage : ContentPage
{
	private readonly ILogger<MainPage> _logger;
	private readonly LogFiles _logFiles;
	private int _clicks;

	public MainPage(ILogger<MainPage> logger, LogFiles logFiles)
	{
		InitializeComponent();
		_logger = logger;
		_logFiles = logFiles;
		FileLabel.Text = logFiles.Folder;
		EndpointLabel.Text = $"Sent to {MauiProgram.IngestUrl}";
	}

	private void OnLogInformation(object? sender, EventArgs e)
	{
		_clicks++;
		_logger.LogInformation("Button pressed {Clicks} times on {Platform}", _clicks, DeviceInfo.Platform.ToString());
	}

	private void OnLogWarning(object? sender, EventArgs e)
	{
		// Scope values are added to every entry logged inside the scope.
		using (_logger.BeginScope(new Dictionary<string, object?> { ["Screen"] = nameof(MainPage) }))
		{
			_logger.LogWarning("Storage almost full on {DeviceModel} ({OsVersion})", DeviceInfo.Current.Model, DeviceInfo.Current.VersionString);
		}
	}

	private void OnLogError(object? sender, EventArgs e)
	{
		try
		{
			throw new InvalidOperationException("Sync with the server failed.");
		}
		catch (InvalidOperationException ex)
		{
			_logger.LogError(ex, "Could not sync {ItemCount} items", 3);
		}
	}

	private async void OnShowLog(object? sender, EventArgs e)
	{
		await LogFiles.FlushAsync(TimeSpan.FromSeconds(5));

		var (file, lines) = await _logFiles.ReadLatestAsync(maxLines: 10);
		FileLabel.Text = file is null ? _logFiles.Folder : Path.Combine(_logFiles.Folder, file);
		LogLabel.Text = lines.Count == 0 ? "The log file is still empty." : string.Join(Environment.NewLine + Environment.NewLine, lines);

		var buffered = _logFiles.BufferedEntries();
		EndpointLabel.Text = buffered == 0
			? $"Sent to {MauiProgram.IngestUrl}: nothing waiting."
			: $"{buffered} entries wait in the offline buffer: {MauiProgram.IngestUrl} did not answer. Start samples/MinimalApi and flush again.";
	}
}
