# Ostrakon

**Ostrakon is a simple, near-zero-config logging library for .NET.** It plugs straight into `Microsoft.Extensions.Logging` and writes to files, the console, SQL Server, PostgreSQL, MySQL, SQLite, Azure Table Storage, Cosmos DB, OpenTelemetry and HTTP endpoints through pluggable *targets*. It aims to be a modern alternative to Serilog and NLog, with a fraction of the setup.

> *Ostraka were the pottery shards on which the ancient Greeks wrote accounts, receipts and notes: simple records, written on whatever medium was at hand. Ostrakon starts from the same idea.*

> [!NOTE]
> Ostrakon is under active development. Version 1.0.0 is the core package (`Mafesoft.Logging.Ostrakon`) and the OpenTelemetry target (`Mafesoft.Logging.Ostrakon.OpenTelemetry`); the other targets arrive in the next minor versions, see the [roadmap](#roadmap). Versions follow [semantic versioning](https://semver.org): major.minor.patch.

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

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddOstrakon();
```

One line. Logs go to JSON Lines files in `./logs`, rolled daily or at 10 MB and kept for 7 days. Relative paths are resolved against the application's base directory, not the current directory, so services and scheduled tasks don't write into a system folder.

Pick targets in code, with optional settings local to each target:

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile(f => { f.Path = "D:/logs"; f.RetainDays = 30; })
    .ToConsole(minLevel: LogLevel.Warning));
```

Or from `appsettings.json`, without touching code. Ostrakon reads `Logging:Ostrakon`, the same place where the built-in providers keep their settings; each key turns on a target, and its value is that target's only required parameter:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
    "Ostrakon": {
      "File": true,
      "Console": true
    }
  }
}
```

`File` and `Console` also accept an object with their settings, e.g. `"File": { "Path": "D:/logs", "Formatter": "PlainText" }`. The target packages follow the same pattern, e.g. `.ToCosmos(conn)` or `"Cosmos": "AccountEndpoint=..."`. See [Configuration](docs/configuration.md) for every option.

## Packages

The core package has no dependencies beyond `Microsoft.Extensions.*`. Each remote target is a separate package, so you only download what you use.

| Package | Method | Version |
|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)`, `ToOpenTelemetry()` for .NET Aspire | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.AzureTable` | `ToAzureTable(conn)` | 1.2.0 |
| `Mafesoft.Logging.Ostrakon.Cosmos` | `ToCosmos(conn)` | 1.2.0 |
| `Mafesoft.Logging.Ostrakon.SqlServer` | `ToSqlServer(conn)` | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.PostgreSql` | `ToPostgreSql(conn)` | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.MySql` | `ToMySql(conn)` | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.Sqlite` | `ToSqlite(path)` | 1.3.0 |

Defaults, dependencies and configuration keys of each package are in [Targets](docs/targets.md).

## How it works

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      in-memory queue,    batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

Only building the entry runs on the calling thread; everything else is asynchronous. Each target has its own buffer, retry policy and circuit breaker: if one goes down, the others keep writing, and batches that cannot be delivered go to a fallback file. When the queue fills up, Trace and Debug go first, Warning and above are never dropped. See [Architecture](docs/architecture.md).

## Extending Ostrakon

A new target is one method:

```csharp
public interface IOstrakonTarget
{
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}

builder.Logging.AddOstrakon(o => o.ToFile().To(new MyTarget(), LogLevel.Error));
```

Batching, retries, circuit breaking and fallback come for free. Enrichers add data to every entry and formatters change the text format. See [Extending Ostrakon](docs/extending.md) and the runnable [`samples/CustomTarget`](samples/CustomTarget).

## .NET MAUI

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app; [`samples/MauiSample`](samples/MauiSample) logs to the app data folder with the core package. From 1.1.0, `UseMauiDefaults()` adds an offline buffer, lifecycle-aware flushing and device properties, and `ToHttp(...)` ships the logs to your server. See [.NET MAUI](docs/maui.md).

## Documentation

- [Configuration](docs/configuration.md): code, `appsettings.json`, File and Console options, pipeline options
- [Architecture](docs/architecture.md): pipeline, data model, enrichers, defaults, reliability
- [Extending Ostrakon](docs/extending.md): targets, enrichers, formatters, publishing a target package
- [Targets](docs/targets.md): every target package and its defaults
- [.NET MAUI](docs/maui.md): logging from client apps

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
│                                     # (target projects are placeholders until their version)
├── tests/
│   ├── Ostrakon.Tests/               # pipeline and target unit tests
│   └── Ostrakon.IntegrationTests/    # remote targets: Azurite, Cosmos emulator, Testcontainers
├── samples/
│   ├── MinimalApi/                   # AddOstrakon() in one line
│   ├── CustomTarget/                 # the WebhookTarget example
│   └── MauiSample/                   # .NET MAUI app (Android, iOS) logging to the app data folder
└── docs/                             # configuration, architecture, extending, targets, MAUI
```

## Building

Requires the .NET 10 SDK (pinned in `global.json`) and, for `samples/MauiSample`, the .NET MAUI workload.

```bash
dotnet workload restore
dotnet build Ostrakon.slnx
dotnet test  Ostrakon.slnx
```

## Releasing

Set `<Version>` in `Directory.Build.props`, then push a matching tag:

```bash
git tag v1.0.0
git push origin v1.0.0
```

The [NuGet](.github/workflows/nuget.yml) workflow runs the tests, packs every package under `src/` (placeholders are skipped), publishes them on nuget.org with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) and creates the GitHub release with the notes of [CHANGELOG.md](CHANGELOG.md). It can also be run by hand from Actions, optionally with a version. Setup is described at the top of the workflow file.

## Roadmap

| Version | Scope |
|---|---|
| 1.0.0 | Provider, async pipeline, `FileTarget`, `ConsoleTarget`, zero-config `AddOstrakon()`, `Logging:Ostrakon` configuration, file fallback, TraceId/SpanId correlation; OpenTelemetry target |
| 1.1.0 | HTTP target; MAUI package (offline buffer, lifecycle, device enricher); MauiSample shipping logs to a server |
| 1.2.0 | Azure Table and Cosmos DB targets |
| 1.3.0 | SQL Server, PostgreSQL, MySQL and SQLite targets |

## License

[MIT](LICENSE) © Federico Mazzanti
