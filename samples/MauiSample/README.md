# MauiSample

A .NET MAUI app for Android and iOS that logs with Ostrakon through the standard `ILogger`, keeps a copy of the logs on
the device and ships them to a server.

```csharp
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()
    .ToFile(f =>
    {
        f.Path = MauiBuilderExtensions.DefaultLogFolder;
        f.FileName = "maui-sample";
    })
    .ToHttp(IngestUrl, h => h.Headers["X-Api-Key"] = "sample-key"));
```

The page has buttons that write Information, Warning (with a scope) and Error (with an exception) entries, and one that
flushes Ostrakon, shows the last lines of the log file and how many entries wait in the offline buffer.

## What `UseMauiDefaults()` does for the app

- **A writable folder.** On Android and iOS the application folder is read-only: the fallback files, the self-log and
  the offline buffer go to `logs` in `FileSystem.AppDataDirectory`, and the file target writes there too.
- **An offline buffer.** When the endpoint cannot be reached, the batches of `ToHttp` wait in
  `logs/buffer/HttpTarget.jsonl` and are sent, oldest first, when it answers again, also at the next launch.
- **A flush when the app goes to the background.** iOS and Android can suspend or kill the app without warning:
  Ostrakon writes what is pending when the window is stopped or destroyed. `App.xaml.cs` has nothing to do.
- **The device on every entry.** `AppVersion`, `Platform`, `OsVersion`, `DeviceModel` and an anonymous `SessionId`.

## The collection endpoint

The logs go to `POST /ingest` of [`samples/MinimalApi`](../MinimalApi), which logs them again in its own files, in the
category `Ingest`, with the platform and the session of the app. Start it first:

```bash
dotnet run --project samples/MinimalApi --urls http://0.0.0.0:5224
```

The app sends to `http://10.0.2.2:5224/ingest` on the Android emulator (the address of the computer it runs on) and to
`http://localhost:5224/ingest` on the iOS simulator. On a real device, set `IngestUrl` in `MauiProgram.cs` to the
address of the computer on the local network. The sample uses plain HTTP towards these addresses only
(`usesCleartextTraffic` on Android, `NSAllowsLocalNetworking` on iOS): a real app uses HTTPS.

Try it without the endpoint: press the buttons, then "Flush and show the log file". The entries are in the log file,
and the page says how many wait in the buffer. Start `samples/MinimalApi` and flush again: they arrive.

## Build and run

Requires the .NET MAUI workload for the SDK pinned in `global.json`:

```bash
dotnet workload restore samples/MauiSample/MauiSample.csproj
dotnet build samples/MauiSample -t:Run -f net10.0-android   # on a running emulator or device
dotnet build samples/MauiSample -t:Run -f net10.0-ios       # on a Mac, or from Windows with a paired Mac
```

The log files are in the app's private data folder: `/data/data/com.mafesoft.ostrakon.mauisample/files/logs` on Android,
`Library/logs` inside the app container on iOS. The "Flush and show the log file" button shows the exact path.

More on MAUI in [.NET MAUI](../../docs/maui.md).
