# .NET MAUI

Reference · [Design document](DESIGN.md#client-applications) · Sample: [`samples/MauiSample`](../samples/MauiSample)

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app. The scenario is different: logs are produced on scattered devices, often offline, by apps that can be suspended or killed at any time, and they need to be collected on a central server.

## The MAUI package

```shell
dotnet add package Mafesoft.Logging.Ostrakon.Maui
dotnet add package Mafesoft.Logging.Ostrakon.Http
```

```csharp
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()                                            // app data folder, offline buffer, lifecycle, device
    .ToFile(f => f.Path = MauiBuilderExtensions.DefaultLogFolder) // optional: a copy on the device
    .ToHttp("https://logs.example.com/ingest",                    // or .ToOpenTelemetry(...)
        h => h.Headers["X-Api-Key"] = "..."));
```

`UseMauiDefaults()` does four things:

- **A writable folder.** On Android and iOS the application folder is read-only: the fallback files and the self-log go to `logs/fallback` in `FileSystem.AppDataDirectory`, the offline buffer to `logs/buffer`. `MauiBuilderExtensions.DefaultLogFolder` is that `logs` folder, for the file target.
- **An offline buffer for the remote targets.** Every target but the file and console ones is wrapped: with nothing waiting, a batch is sent straight away; when the send fails, the batch goes to a file on disk, `{TargetType}.jsonl`, and new batches queue behind it. What is on disk is sent, oldest first, when the endpoint answers again: at the next batch after `RetryInterval`, at every flush, also at the next launch of the app. A phone without network loses nothing, and the buffer is the fallback: no retries are spent on a network that is not there.
- **A flush when the app goes to the background.** When a window is stopped or destroyed, Ostrakon writes what is still in memory: iOS and Android can suspend or kill an app in the background without warning. Within `FlushTimeout`; an endpoint that does not answer leaves the entries in the buffer.
- **The device on every entry.** `AppVersion`, `Platform`, `OsVersion`, `DeviceModel` and `SessionId`, a random id new at every launch, so the entries of one run are found together. No personal data: not the device name, not the user.

| Option | Default | Description |
|---|---|---|
| `LogFolder` | `logs` in `FileSystem.AppDataDirectory` | The folder of the fallback files, the self-log and the buffer |
| `OfflineBuffer` | `true` | Keep the batches of the remote targets on disk while they cannot be sent |
| `MaxBufferBytes` | 5 MB | The most a buffer keeps; beyond it the oldest Trace and Debug go first, then Information, then the oldest of the others |
| `RetryInterval` | 30 s | After a failed send, how long new batches go straight to disk; a flush always tries |
| `FlushOnBackground` | `true` | Flush when a window is stopped or destroyed |
| `FlushTimeout` | 2 s | How long that flush may take |
| `DeviceProperties` | `true` | Add the device properties to every entry |

```csharp
o.UseMauiDefaults(m => { m.MaxBufferBytes = 1024 * 1024; m.RetryInterval = TimeSpan.FromMinutes(2); });
```

[`samples/MauiSample`](../samples/MauiSample) does exactly this, and sends to the collection endpoint of [`samples/MinimalApi`](../samples/MinimalApi); without it running, the page shows the entries waiting in the buffer.

The package targets `net10.0` and uses only the cross-platform API of MAUI (`FileSystem`, `DeviceInfo`, `AppInfo`, the events of `Window`): the app brings the Android and iOS implementation with its own MAUI packages.

## Rules for client apps

- **No direct database connections.** An app must never ship the connection string of a database or a storage account: anyone can extract it from the package. On the client use only `ToHttp` to an endpoint of your own, or `ToOpenTelemetry` to a collector, and let the server write to the databases. An API key in the app can be extracted too: let it only allow writing logs, and limit the requests on the server.
- **Offline first.** The buffer is on disk and capped; the low levels go first when it is full.
- **Compressed batches.** `ToHttp` sends one gzip-compressed request per batch, never one per line: less battery and less data.
- **No personal data by default.** The device properties identify a model and a session, not a person. What the app logs is up to the app.

## Without the package

The core package works in MAUI apps too, with the two adjustments that `UseMauiDefaults()` makes:

```csharp
var logFolder = Path.Combine(FileSystem.AppDataDirectory, "logs");
builder.Logging.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = Path.Combine(logFolder, "fallback"))
    .ToFile(f => f.Path = logFolder));
```

and a flush when the window is stopped or destroyed, in `App.xaml.cs`:

```csharp
window.Stopped += async (_, _) => await FlushAsync();
```
