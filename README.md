# Ostrakon

**Ostrakon is a simple, near-zero-config logging library for .NET.** It plugs straight into `Microsoft.Extensions.Logging` and writes to files, the console, SQL Server, PostgreSQL, MySQL, SQLite, Azure Table Storage, Cosmos DB, OpenTelemetry and HTTP endpoints through pluggable *targets*. It aims to be a modern alternative to Serilog and NLog, with a fraction of the setup.

> *Ostraka were the pottery shards on which the ancient Greeks wrote accounts, receipts and notes: simple records, written on whatever medium was at hand. Ostrakon starts from the same idea.*

> [!NOTE]
> Ostrakon is under active development. Version 1.0.0 is the core package (`Mafesoft.Logging.Ostrakon`); the other targets arrive in the next minor versions, see the [roadmap](#roadmap). Versions follow [semantic versioning](https://semver.org): major.minor.patch.

## Why Ostrakon

Serilog and NLog were born before .NET had a built-in logging system, and they still show it: a second logger and a second configuration model next to the standard one. Ostrakon starts from `Microsoft.Extensions.Logging` (MEL) and covers the same scenarios with far less configuration.

| | Typical approach (Serilog / NLog) | Ostrakon |
|---|---|---|
| Integration | Own logger, bridged to MEL | A plain MEL `ILoggerProvider` |
| Levels and filters | Own configuration (MinimumLevel, overrides, rules) | Only the standard `Logging:LogLevel` |
| Target configuration | Many options per target, often in a dedicated format | One required parameter, everything else defaults |
| New target | Library-specific interfaces and conventions | One method: `WriteAsync(batch)` |
| Remote reliability | Depends on each target | Same retry, circuit breaker and fallback for every target |

### Design principles

- **Plugs into the standard provider.** Application code keeps using `ILogger<T>` and never depends on Ostrakon.
- **Conventions over configuration.** Every target works with its defaults; you only supply what is essential, such as a connection string.
- **No duplicated configuration.** Log levels come from the standard `Logging:LogLevel` section, and targets from `Logging:Ostrakon` next to it. Ostrakon has no filtering system of its own.
- **One main extension point.** Writing a new target means implementing one method.
- **Never slow the application down.** Writes are asynchronous and batched, and targets are isolated from each other.

## Getting started

### Level 1: zero configuration

One line. Logs go to JSON Lines files in `./logs`, rolled daily and kept for 7 days. Relative paths are resolved against the application's base directory, not the current directory, so services and scheduled tasks don't write into a system folder.

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddOstrakon();
```

### Level 2: pick targets fluently

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()                                  // sensible defaults
    .ToAzureTable(cfg["Storage"])              // just the connection string
    .ToCosmos(cfg["Cosmos"])
    .ToOpenTelemetry("http://collector:4317"));
```

Advanced options exist, but they are optional and local to each target:

```csharp
o.ToFile(f => { f.Path = "D:/logs"; f.RetainDays = 30; });
```

Every registration accepts an optional minimum level:

```csharp
o.ToCosmos(conn, minLevel: LogLevel.Warning);
```

### Level 3: from appsettings.json, without touching code

When `AddOstrakon()` is called without arguments, Ostrakon reads the `Logging:Ostrakon` section if it exists, the same place where the built-in providers keep their settings (`Logging:Console`, `Logging:EventLog`). Each key turns on a target, and its value is that target's only required parameter.

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
    "Ostrakon": {
      "File": true,
      "AzureTable": "DefaultEndpointsProtocol=https;AccountName=...",
      "Cosmos": "AccountEndpoint=https://...;AccountKey=...",
      "PostgreSql": "Host=db;Database=app;Username=...;Password=...",
      "OpenTelemetry": "http://collector:4317"
    }
  }
}
```

`LogLevel` inside the section keeps its standard meaning: level filters for Ostrakon only, for example `"Ostrakon": { "LogLevel": { "Default": "Warning" }, ... }` to keep Information entries out of Ostrakon's targets while other providers still get them.

## Packages

The core package has no dependencies beyond `Microsoft.Extensions.*`. Each remote target is a separate package, so you only download what you use.

| Package | Method | Defaults | Dependency |
|---|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | `./logs/{app}-{date}.jsonl`, rolled daily or at 10 MB, kept 7 days | none |
| `Mafesoft.Logging.Ostrakon.AzureTable` | `ToAzureTable(conn)` | Table `OstrakonLogs`; PartitionKey = `yyyyMMdd`, RowKey = inverted ticks (newest first) | Azure.Data.Tables |
| `Mafesoft.Logging.Ostrakon.Cosmos` | `ToCosmos(conn)` | Database `ostrakon`, container `logs`, partition `/day`, TTL 30 days | Microsoft.Azure.Cosmos |
| `Mafesoft.Logging.Ostrakon.SqlServer` | `ToSqlServer(conn)` | Table `OstrakonLogs` created if missing; writes with `SqlBulkCopy` | Microsoft.Data.SqlClient |
| `Mafesoft.Logging.Ostrakon.PostgreSql` | `ToPostgreSql(conn)` | Table `ostrakon_logs` created if missing; properties in a `jsonb` column; binary `COPY` | Npgsql |
| `Mafesoft.Logging.Ostrakon.MySql` | `ToMySql(conn)` | Table `ostrakon_logs` created if missing; properties in a `JSON` column; multi-row `INSERT` | MySqlConnector |
| `Mafesoft.Logging.Ostrakon.Sqlite` | `ToSqlite(path)` | File `./logs/ostrakon.db`; WAL mode; one transaction per batch | Microsoft.Data.Sqlite |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)` | OTLP log export with TraceId/SpanId correlation | OpenTelemetry.Exporter.OpenTelemetryProtocol |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | POSTs gzip-compressed JSON batches to a collection endpoint; optional auth header | none (`HttpClient`) |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | Offline buffer in `AppDataDirectory`, flush when the app goes to background, device enricher | Microsoft.Maui.Essentials |

Planned: `ToBlob`, `ToElastic`, `ToSeq`, following the same idea of one required parameter.

### Relational databases

The four SQL targets share a `RelationalTarget` base class in the core package, built only on `System.Data.Common`. Each package adds its driver and a *dialect*: the table creation script and the fastest way to write a batch to that database. Supporting another relational database (Oracle, MariaDB, ...) means writing only the dialect.

All database targets use the same columns, so logs can be queried the same way everywhere:

```
Id | Timestamp | Level | Category | EventId | Message | Template
   | Properties (JSON) | Exception | TraceId | SpanId | MachineName | Application
```

## Architecture

A log message goes through five stages. Only the first one runs on the calling thread; everything else is asynchronous.

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      bounded Channel     batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

| Component | Responsibility |
|---|---|
| `OstrakonLoggerProvider` | Implements `ILoggerProvider` and `ISupportExternalScope`. The only contact point with MEL. |
| `OstrakonLogger` | Turns a log call into an immutable `LogEntry`, applies enrichers and enqueues it. The only part that runs on the calling thread. |
| `OstrakonQueue` | A bounded `Channel<LogEntry>`. When full, it drops Trace/Debug first, never Warning or Error. |
| `Dispatcher` | Background service that builds batches (100 entries or 2 seconds) and hands them to each target. |
| `TargetRunner` | Wraps each target with a buffer, exponential retry, a circuit breaker and a file fallback. |
| `IOstrakonTarget` | The write contract. The only thing a new target has to implement. |

Each target has its own buffer, retry policy and circuit breaker: if one goes down, the others keep writing. If a remote target stays unreachable, its batches are diverted to the fallback file.

### Data model

Every target receives the same object, already enriched and ready to serialize:

```csharp
public sealed record LogEntry(
    DateTimeOffset Timestamp,
    LogLevel       Level,
    string         Category,        // e.g. "MyApp.Orders.OrderService"
    EventId        EventId,
    string         Message,         // already formatted
    string?        Template,        // e.g. "Order {OrderId} created"
    IReadOnlyDictionary<string, object?> Properties,  // OrderId, scopes, enrichers...
    string?        Exception,       // exception.ToString()
    string?        TraceId,         // from Activity.Current
    string?        SpanId);
```

Default enrichers add `MachineName`, `Application` (entry assembly name), `Environment` (from `IHostEnvironment`) and `TraceId`/`SpanId`.

## Extending Ostrakon

Ostrakon has three extension points, in order of importance. The first covers almost every case.

### Targets: write to a new destination

```csharp
public interface IOstrakonTarget
{
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}
```

One method that receives a batch. Batching, retry, circuit breaking and fallback are handled by the `TargetRunner`; the target only writes. Targets that need setup (for example, creating a table) can derive from the optional base class:

```csharp
public abstract class OstrakonTarget : IOstrakonTarget, IAsyncDisposable
{
    public virtual ValueTask InitializeAsync(CancellationToken ct) => default;   // once, at startup
    public abstract ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
    public virtual ValueTask FlushAsync(CancellationToken ct) => default;        // at shutdown
    public virtual ValueTask DisposeAsync() => default;
}
```

Example: a target that posts errors to a webhook (Teams, Slack, ...):

```csharp
public sealed class WebhookTarget(HttpClient http, Uri url) : IOstrakonTarget
{
    public async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        // One request per batch: on failure Ostrakon retries the whole batch, nothing is sent twice
        var text = string.Join('\n', batch.Select(e => $"[{e.Level}] {e.Category}: {e.Message}"));
        using var response = await http.PostAsJsonAsync(url, new { text }, ct);
        response.EnsureSuccessStatusCode();   // throwing asks Ostrakon to retry
    }
}

// An extension method makes it look like an official target
public static class WebhookTargetExtensions
{
    private static readonly HttpClient Http = new();

    public static OstrakonBuilder ToWebhook(this OstrakonBuilder b, string url, LogLevel minLevel = LogLevel.Error)
        => b.To(new WebhookTarget(Http, new Uri(url)), minLevel);
}

builder.Logging.AddOstrakon(o => o.ToFile().ToWebhook("https://..."));
```

The level filter is the `minLevel` of the registration, not a `Where` inside the target. `samples/CustomTarget` is a runnable version, with a local receiver in place of Teams or Slack.

Ways to register a target:

- `o.To(new MyTarget())`: a ready-made instance.
- `o.To<MyTarget>()`: created by the DI container, with dependencies injected.
- `o.To(sp => ...)`: a factory, for parameters plus dependencies.

### Enrichers: add data to every entry

```csharp
public interface IOstrakonEnricher
{
    void Enrich(LogEntryBuilder entry);   // entry.Add("TenantId", ...)
}

o.Enrich<TenantEnricher>();               // resolved from DI, e.g. reads HttpContext
```

### Formatters: change the text format

Used only by text targets (file, console). The default is JSON Lines; a readable single-line format is included.

```csharp
public interface IOstrakonFormatter
{
    void Format(LogEntry entry, TextWriter writer);
}

o.ToFile(f => f.Formatter = OstrakonFormatters.PlainText);
```

### Third-party target packages

Convention for publishing a target: a package named `Ostrakon.Targets.<Name>` (or under your own namespace), a `To<Name>` extension method on `OstrakonBuilder` and, optionally, a key for `appsettings.json`:

```csharp
OstrakonConfiguration.RegisterKey("Webhook", (b, value) => b.ToWebhook(value));
```

## Defaults

The defaults are the real interface of the library: they should suit most projects without being touched.

| Setting | Default | Reason |
|---|---|---|
| Minimum level | Whatever `Logging:LogLevel` says | No duplicated configuration |
| Batch size | 100 entries or 2 seconds | Few round trips to remote services |
| Queue capacity | 10,000 entries | Absorbs spikes without using too much memory |
| Queue full | Drop Trace/Debug, then Information | Errors are never the first to go |
| Retry | 3 attempts, exponential backoff | Handles transient outages |
| Circuit breaker | Opens after 5 failed batches, for 30 s | Don't hammer a service that is already down |
| Fallback | File in `./logs/fallback` | No logs lost when the cloud doesn't answer |
| Shutdown | Flush for up to 5 s | Last messages are saved on exit |

## Reliability and performance

- **The calling thread stays free.** The only synchronous work is building the `LogEntry` and writing it to the channel. `IsEnabled` is handled by MEL, so disabled levels cost nothing.
- **Works with `[LoggerMessage]`.** Source-generated log methods work unchanged.
- **Native AOT and trimming.** No reflection in the core; `appsettings.json` binding uses an explicit key registry.
- **Self-logging.** Ostrakon's internal errors (a failing target) go to `System.Diagnostics.Debug` and to the fallback file, never into an infinite logging loop.
- **Clean shutdown.** The provider hooks into `IHostApplicationLifetime` and drains the queue before exit; outside the generic host, `Dispose` does the same.

## .NET MAUI

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app. The scenario is different: logs are produced on scattered devices and must be collected on a central server.

```csharp
var builder = MauiApp.CreateBuilder();
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()                              // offline buffer, lifecycle, device info
    .ToHttp("https://logs.example.com/ingest"));    // or .ToOpenTelemetry(...)
```

Rules for client apps:

- **No direct database connections.** An app must never ship connection strings for SQL Server, Cosmos DB or Azure Table: anyone can extract them from the package. On the client, use only `ToHttp` (to your own endpoint) or `ToOpenTelemetry` (to an OpenTelemetry Collector); the server writes to the databases.
- **Offline first.** Batches are saved to a local buffer in `FileSystem.AppDataDirectory` and sent when the network is back. The buffer is capped (5 MB by default); beyond that, lower levels are dropped first.
- **Compressed batches.** Logs are sent in gzip-compressed batches, never one request per line, saving battery and data.
- **Lifecycle aware.** iOS and Android can suspend or kill the app without warning. `UseMauiDefaults()` calls `FlushAsync()` when the app goes to background, and always writes to disk before trying to send.
- **Trimming and AOT.** Serialization uses `System.Text.Json` source generators and the libraries are marked `IsAotCompatible`.
- **Privacy.** Personal data is not sent by default; the session ID is anonymous and regenerated on every launch.

The MAUI package adds `AppVersion`, `Platform`, `OsVersion`, `DeviceModel` and an anonymous `SessionId` to every entry.

On the server, a planned Minimal API helper will expose the ingestion endpoint in one line and feed the batches into the same pipeline:

```csharp
app.MapOstrakonIngest("/ingest").RequireAuthorization();   // planned
```

## Repository layout

Projects use short names (`Ostrakon`, `Ostrakon.Cosmos`, ...); the assemblies, root namespaces and NuGet packages they produce are named `Mafesoft.Logging.Ostrakon`, `Mafesoft.Logging.Ostrakon.Cosmos`, and so on.

```
Ostrakon/
├── Ostrakon.slnx
├── src/
│   ├── Ostrakon/                     # core + File + Console targets
│   ├── Ostrakon.AzureTable/
│   ├── Ostrakon.Cosmos/
│   ├── Ostrakon.SqlServer/
│   ├── Ostrakon.PostgreSql/
│   ├── Ostrakon.MySql/
│   ├── Ostrakon.Sqlite/
│   ├── Ostrakon.OpenTelemetry/
│   ├── Ostrakon.Http/                # ships batches to a collection endpoint
│   └── Ostrakon.Maui/                # offline buffer, lifecycle, device info
├── tests/
│   ├── Ostrakon.Tests/               # pipeline and target unit tests
│   └── Ostrakon.IntegrationTests/    # Azurite, Cosmos emulator, Testcontainers
├── samples/
│   ├── MinimalApi/                   # AddOstrakon() in one line
│   ├── CustomTarget/                 # the WebhookTarget example
│   └── MauiSample/                   # .NET MAUI app (Android, iOS) logging to the app data folder
└── docs/
```

## Building

Requires the .NET 10 SDK (pinned in `global.json`) and, for `samples/MauiSample`, the .NET MAUI workload.

```bash
dotnet workload restore
dotnet build Ostrakon.slnx
dotnet test  Ostrakon.slnx
```

## Roadmap

| Version | Scope |
|---|---|
| 1.0.0 | Provider, async pipeline, `FileTarget`, `ConsoleTarget`, zero-config `AddOstrakon()`, `Logging:Ostrakon` configuration, file fallback, TraceId/SpanId correlation |
| 1.1.0 | OpenTelemetry target |
| 1.2.0 | Azure Table and Cosmos DB targets |
| 1.3.0 | SQL Server, PostgreSQL, MySQL and SQLite targets |
| 1.4.0 | HTTP target; MAUI package (offline buffer, lifecycle, device enricher); MauiSample shipping logs to a server |

## License

[MIT](LICENSE) © Federico Mazzanti
