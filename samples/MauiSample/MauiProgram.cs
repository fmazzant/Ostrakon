using Mafesoft.Logging.Ostrakon;
using Microsoft.Extensions.Logging;

namespace MauiSample;

public static class MauiProgram
{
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

		// On Android and iOS the application folder is read-only, so files and the fallback
		// go to the app data folder. The Ostrakon.Maui package (version 1.1.0) will do this in
		// UseMauiDefaults(), together with an offline buffer and ToHttp(...) to ship logs to a server.
		var logFolder = Path.Combine(FileSystem.AppDataDirectory, "logs");
		builder.Logging.AddOstrakon(o => o
			.Configure(x => x.FallbackPath = Path.Combine(logFolder, "fallback"))
			.ToFile(f =>
			{
				f.Path = logFolder;
				f.FileName = "maui-sample";
			}));

#if DEBUG
		builder.Logging.AddDebug();
		builder.Logging.SetMinimumLevel(LogLevel.Debug);
#endif

		builder.Services.AddSingleton(new LogFiles(logFolder));
		builder.Services.AddTransient<MainPage>();

		return builder.Build();
	}
}
