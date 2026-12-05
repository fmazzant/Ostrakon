# MauiSample

A .NET MAUI app for Android and iOS that logs with Ostrakon through the standard `ILogger`.

```csharp
var logFolder = Path.Combine(FileSystem.AppDataDirectory, "logs");
builder.Logging.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = Path.Combine(logFolder, "fallback"))
    .ToFile(f =>
    {
        f.Path = logFolder;
        f.FileName = "maui-sample";
    }));
```

The page has buttons that write Information, Warning (with a scope) and Error (with an exception) entries, and one that flushes Ostrakon and shows the last lines of the log file.

## What a mobile app needs

- **A writable folder.** On Android and iOS the application folder is read-only, so the files and the fallback go to `FileSystem.AppDataDirectory`.
- **A flush when the app goes to the background.** iOS and Android can suspend or kill the app without warning. `App.xaml.cs` flushes when the window is stopped or destroyed.

From version 1.1.0, the `Mafesoft.Logging.Ostrakon.Maui` package does both in `UseMauiDefaults()`, adds an offline buffer and device properties, and the app can ship its logs to a server with `ToHttp(...)` instead of keeping them on the device:

```csharp
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()
    .ToHttp("https://logs.example.com/ingest"));
```

## Build and run

Requires the .NET MAUI workload for the SDK pinned in `global.json`:

```bash
dotnet workload restore samples/MauiSample/MauiSample.csproj
dotnet build samples/MauiSample -t:Run -f net10.0-android   # on a running emulator or device
dotnet build samples/MauiSample -t:Run -f net10.0-ios       # on a Mac, or from Windows with a paired Mac
```

The log files are in the app's private data folder: `/data/data/com.mafesoft.ostrakon.mauisample/files/logs` on Android, `Library/logs` inside the app container on iOS. The "Flush and show the log file" button shows the exact path.

What the MAUI package will add, and the rules for logging from client apps, are in [.NET MAUI](../../docs/maui.md).
