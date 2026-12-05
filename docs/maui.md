# .NET MAUI

Reference · [Design document](DESIGN.md#client-applications-planned-110) · Sample: [`samples/MauiSample`](../samples/MauiSample) · Work plan: [1.1.0](ROADMAP.md#110-http-and-maui)

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app. The scenario is different: logs are produced on scattered devices and often need to be collected on a central server.

## Today: the core package

The core package already works in MAUI apps, with two adjustments that [`samples/MauiSample`](../samples/MauiSample) shows:

- **A writable folder.** On Android and iOS the application folder is read-only, so the files and the fallback go to `FileSystem.AppDataDirectory`.
- **A flush when the app goes to background.** iOS and Android can suspend or kill the app without warning: flush when the window is stopped or destroyed.

```csharp
var logFolder = Path.Combine(FileSystem.AppDataDirectory, "logs");
builder.Logging.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = Path.Combine(logFolder, "fallback"))
    .ToFile(f => f.Path = logFolder));
```

## From 1.1.0: the MAUI package *(planned)*

`Mafesoft.Logging.Ostrakon.Maui` does both in one call, and with the HTTP target ships the logs to your server:

```csharp
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()                              // offline buffer, lifecycle, device info
    .ToHttp("https://logs.example.com/ingest"));    // or .ToOpenTelemetry(...)
```

Rules for client apps:

- **No direct database connections.** An app must never ship connection strings for SQL Server, Cosmos DB or Azure Table: anyone can extract them from the package. On the client, use only `ToHttp` (to your own endpoint) or `ToOpenTelemetry` (to an OpenTelemetry Collector); the server writes to the databases.
- **Offline first.** Batches are saved to a local buffer in `FileSystem.AppDataDirectory` and sent when the network is back. The buffer is capped (5 MB by default); beyond that, lower levels are dropped first.
- **Compressed batches.** Logs are sent in gzip-compressed batches, never one request per line, saving battery and data.
- **Lifecycle aware.** `UseMauiDefaults()` calls `FlushAsync()` when the app goes to background, and always writes to disk before trying to send.
- **Trimming and AOT.** Serialization uses `System.Text.Json` source generators and the libraries are marked `IsAotCompatible`.
- **Privacy.** Personal data is not sent by default; the session id is anonymous and regenerated on every launch.

The package adds `AppVersion`, `Platform`, `OsVersion`, `DeviceModel` and an anonymous `SessionId` to every entry.

On the server, a Minimal API helper will expose the ingestion endpoint in one line and feed the batches into the same pipeline:

```csharp
app.MapOstrakonIngest("/ingest").RequireAuthorization();
```
