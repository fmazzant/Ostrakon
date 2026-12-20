using Mafesoft.Logging.Ostrakon;
using Microsoft.Extensions.Logging;

namespace MauiSample;

public static class MauiProgram
{
	/// <summary>
	/// The collection endpoint of samples/MinimalApi (dotnet run --project samples/MinimalApi). The Android emulator
	/// reaches the computer it runs on at 10.0.2.2; the iOS simulator shares its network. On a real device, use the
	/// address of the computer on the local network, and HTTPS outside a sample.
	/// </summary>
	public static string IngestUrl { get; } = DeviceInfo.Platform == DevicePlatform.Android
		? "http://10.0.2.2:5224/ingest"
		: "http://localhost:5224/ingest";

	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

		// UseMauiDefaults(): Ostrakon's files in the app data folder, an offline buffer for ToHttp while the
		// endpoint cannot be reached, a flush when the app goes to the background, the device on every entry.
		// The file target keeps a copy on the device, so the page can show it.
		builder.Logging.AddOstrakon(o => o
			.UseMauiDefaults()
			.ToFile(f =>
			{
				f.Path = MauiBuilderExtensions.DefaultLogFolder;
				f.FileName = "maui-sample";
			})
			.ToHttp(IngestUrl, h => h.Headers["X-Api-Key"] = "sample-key"));

#if DEBUG
		builder.Logging.AddDebug();
		builder.Logging.SetMinimumLevel(LogLevel.Debug);
#endif

		builder.Services.AddSingleton(new LogFiles(MauiBuilderExtensions.DefaultLogFolder));
		builder.Services.AddTransient<MainPage>();

		return builder.Build();
	}
}
