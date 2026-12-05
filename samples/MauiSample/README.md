# MauiSample

A .NET MAUI app (Android, iOS, Mac Catalyst, Windows) that logs with Ostrakon through the standard `ILogger`.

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

From version 0.5, the `Mafesoft.Logging.Ostrakon.Maui` package does both in `UseMauiDefaults()`, adds an offline buffer and device properties, and the app can ship its logs to a server with `ToHttp(...)` instead of keeping them on the device:

```csharp
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()
    .ToHttp("https://logs.example.com/ingest"));
```

## Build and run

Requires the .NET MAUI workload for the SDK pinned in `global.json`:

```bash
dotnet workload restore samples/MauiSample/MauiSample.csproj
dotnet build samples/MauiSample -f net10.0-windows10.0.19041.0
```

On Windows the log file is in `%LOCALAPPDATA%\User Name\com.mafesoft.ostrakon.mauisample\Data\logs`.
