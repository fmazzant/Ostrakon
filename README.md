# Ostrakon

> **Project status:** version **1.0.0** is complete and about to be released: the core package, `Mafesoft.Logging.Ostrakon`, with the file and console targets, and the OpenTelemetry target, `Mafesoft.Logging.Ostrakon.OpenTelemetry`, which works with .NET Aspire out of the box. The other targets arrive in the next minor versions, see the [roadmap](#roadmap). Versions follow [semantic versioning](https://semver.org): major.minor.patch.
>
> Ostrakon logs with **one line**, `builder.Logging.AddOstrakon()`, and needs nothing else: JSON Lines files next to the application, one a day, kept 7 days. Where the logs go is decided in `appsettings.json`, next to the levels, never in the code that logs: `"Ostrakon": { "File": true, "OpenTelemetry": "http://collector:4317" }`.

What is built, version by version:

- **Core (1.0.0):** a provider of `Microsoft.Extensions.Logging` with an asynchronous, batched pipeline; the file target (JSON Lines or plain text, a file a day, a new one at the size limit, old files deleted, a file per group of levels) and the console target; zero-config `AddOstrakon()` and the `Logging:Ostrakon` section; retries, circuit breaker and a fallback file for every target; enrichers, formatters, TraceId and SpanId on every entry.
- **OpenTelemetry (1.0.0):** OTLP export over gRPC or HTTP/protobuf, one request per batch; endpoint, protocol and service from the standard `OTEL_*` variables, so a .NET Aspire project needs no settings.
- **Next:** the HTTP target and the MAUI package (1.1.0), Azure Table and Cosmos DB (1.2.0), SQL Server, PostgreSQL, MySQL and SQLite (1.3.0).

Read the [design document](docs/DESIGN.md) for the whole picture and the [work plan](docs/ROADMAP.md) for what comes next; follow the [tutorial](docs/tutorial/README.md), 11 chapters each with a runnable lesson whose output is tested, to try what is built; and look at the [samples](#build-and-test): a Minimal API set up in one line, a target of your own posting to a chat webhook, a .NET MAUI app.

## What is Ostrakon

Ostrakon is a simple, near-zero-config **logging library for .NET**. It plugs straight into `Microsoft.Extensions.Logging` and writes to files, the console, OpenTelemetry and, with the next packages, HTTP endpoints, Azure Table Storage, Cosmos DB, SQL Server, PostgreSQL, MySQL and SQLite, through pluggable **targets**. It aims to be a modern alternative to Serilog and NLog, with a fraction of the setup.

> *Ostraka were the pottery shards on which the ancient Greeks wrote accounts, receipts and notes: simple records, written on whatever medium was at hand. Ostrakon starts from the same idea.*

Serilog and NLog were born before .NET had a logging system of its own, and they still show it: a second logger and a second configuration model next to the standard one. Ostrakon starts from `Microsoft.Extensions.Logging` (MEL) and covers the same scenarios with far less configuration.

| | Typical approach (Serilog / NLog) | Ostrakon |
|---|---|---|
| Integration | Own logger, bridged to MEL | A plain MEL `ILoggerProvider` |
| Levels and filters | Own configuration (MinimumLevel, overrides, rules) | Only the standard `Logging:LogLevel` |
| Target configuration | Many options per target, often in a dedicated format | One required parameter, everything else defaults |
| New target | Library-specific interfaces and conventions | One method: `WriteAsync(batch)` |
| Remote reliability | Depends on each target | Same retry, circuit breaker and fallback for every target |

## Key decisions

- **A provider of the standard logging.** Application code keeps using `ILogger<T>` and never depends on Ostrakon.
- **Conventions over configuration.** Every target works with its defaults; you only supply what is essential, such as a connection string.
- **No duplicated configuration.** Log levels come from the standard `Logging:LogLevel` section, and targets from `Logging:Ostrakon` next to it. Ostrakon has no filtering system of its own.
- **One main extension point.** Writing a new target means implementing one method.
- **Never slow the application down.** Writes are asynchronous and batched, and targets are isolated from each other.

Technical names: assemblies, namespaces and NuGet packages `Mafesoft.Logging.Ostrakon.*` (projects and folders keep the short name, such as `Ostrakon.Cosmos`).

## Example: one line

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddOstrakon();
```

Logs go to JSON Lines files in `./logs`, rolled daily or at 10 MB and kept for 7 days. Relative paths are resolved against the application's base directory, not the current directory, so services and scheduled tasks don't write into a system folder. [Tutorial chapter 1](docs/tutorial/01-a-first-log.md).

## Example: targets in code

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile(f => { f.Path = "D:/logs"; f.RetainDays = 30; })
    .ToConsole(minLevel: LogLevel.Warning)
    .ToOpenTelemetry("http://collector:4317"));
```

Each target has optional settings local to it, and a `minLevel` that filters it after the standard levels ([chapter 2](docs/tutorial/02-levels-and-filters.md)). Every option is in [Configuration](docs/configuration.md).

## Example: from appsettings.json

Ostrakon reads `Logging:Ostrakon`, the same place where the built-in providers keep their settings. Each key turns on a target, and its value is that target's only required parameter:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
    "Ostrakon": {
      "File": { "Path": "D:/logs", "Formatter": "PlainText", "SplitByLevel": true },
      "OpenTelemetry": "http://collector:4317"
    }
  }
}
```

`File` and `Console` also accept `true`, or an object with their settings. The key of a target package works without code: Ostrakon loads `Mafesoft.Logging.Ostrakon.{Key}` the first time it meets the key. A wrong key or value does not stop the application: it is ignored and reported in the self-log. [Chapter 5](docs/tutorial/05-from-appsettings.md).

## Example: .NET Aspire

```csharp
builder.Logging.AddOstrakon(o => o.ToFile().ToOpenTelemetry());
```

Without an endpoint, the OpenTelemetry target reads the standard `OTEL_*` variables an Aspire AppHost gives its projects: the logs appear in the dashboard, next to the traces of the same request. [Chapter 11](docs/tutorial/11-opentelemetry-and-aspire.md).

## Example: a target of your own

```csharp
public interface IOstrakonTarget
{
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}

builder.Logging.AddOstrakon(o => o.ToFile().To(new MyTarget(), LogLevel.Error));
```

Batching, retries, circuit breaking and fallback come for free. Enrichers add data to every entry and formatters change the text format. [Chapters 8 and 9](docs/tutorial/08-a-target-of-your-own.md), [Extending Ostrakon](docs/extending.md) and the runnable [`samples/CustomTarget`](samples/CustomTarget).

## How it works

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      in-memory queue,    batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

Only building the entry runs on the calling thread; everything else is asynchronous. Each target has its own buffer, retry policy and circuit breaker: if one goes down, the others keep writing, and batches that cannot be delivered go to a fallback file. When the queue fills up, Trace and Debug go first, Warning and above are never dropped. See the [design document](docs/DESIGN.md#architecture), and [chapters 6 and 7](docs/tutorial/06-batches-flush-and-shutdown.md) of the tutorial.

## .NET MAUI

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app; [`samples/MauiSample`](samples/MauiSample) logs to the app data folder with the core package. From 1.1.0, `UseMauiDefaults()` adds an offline buffer, lifecycle-aware flushing and device properties, and `ToHttp(...)` ships the logs to your server. See [.NET MAUI](docs/maui.md).

## Packages

The core package has no dependencies beyond `Microsoft.Extensions.*`. Each remote target is a separate package, so you only download what you use.

| Package | Method | Config key | Version |
|---|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | `File`, `Console` | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)`, `ToOpenTelemetry()` for .NET Aspire | `OpenTelemetry` | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | `Http` | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.AzureTable` | `ToAzureTable(conn)` | `AzureTable` | 1.2.0 |
| `Mafesoft.Logging.Ostrakon.Cosmos` | `ToCosmos(conn)` | `Cosmos` | 1.2.0 |
| `Mafesoft.Logging.Ostrakon.SqlServer` | `ToSqlServer(conn)` | `SqlServer` | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.PostgreSql` | `ToPostgreSql(conn)` | `PostgreSql` | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.MySql` | `ToMySql(conn)` | `MySql` | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.Sqlite` | `ToSqlite(path)` | `Sqlite` | 1.3.0 |

Defaults, dependencies and configuration keys of each package are in [Targets](docs/targets.md).

## Install

The packages go on [NuGet](https://www.nuget.org/packages?q=Mafesoft.Logging.Ostrakon), for .NET 10, all with the same version.

```bash
dotnet add package Mafesoft.Logging.Ostrakon                  # the provider, the file and console targets
dotnet add package Mafesoft.Logging.Ostrakon.OpenTelemetry    # OTLP export, .NET Aspire
```

## Documentation

| Document | What it is |
|---|---|
| [Design document](docs/DESIGN.md) | The goals, the architecture, the data model, the configuration, the defaults and their reasons, reliability, the extension points, the targets |
| [Work plan](docs/ROADMAP.md) | Every version broken into activities, with their state |
| [Tutorial](docs/tutorial/README.md) | 11 chapters, each with a runnable lesson whose output is tested |
| [Configuration](docs/configuration.md) | Reference: `AddOstrakon()` in code and from `appsettings.json`, the File and Console options, the pipeline options |
| [Targets](docs/targets.md) | Reference: every target package, its defaults and dependencies |
| [Extending Ostrakon](docs/extending.md) | Reference: targets, enrichers, formatters, publishing a target package |
| [.NET MAUI](docs/maui.md) | Logging from client apps: what works today and what the MAUI package adds |
| [Changelog](CHANGELOG.md) | What changed in each released version |

## Roadmap

| Version | Scope |
|---|---|
| 1.0.0 | Provider, async pipeline, `FileTarget`, `ConsoleTarget`, zero-config `AddOstrakon()`, `Logging:Ostrakon` configuration, file fallback, TraceId/SpanId correlation; OpenTelemetry target |
| 1.1.0 | HTTP target; MAUI package (offline buffer, lifecycle, device enricher); MauiSample shipping logs to a server |
| 1.2.0 | Azure Table and Cosmos DB targets |
| 1.3.0 | SQL Server, PostgreSQL, MySQL and SQLite targets |

Each version is broken into activities in the [work plan](docs/ROADMAP.md).

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) (pinned in `global.json`) and, for `samples/MauiSample` only, the .NET MAUI workload. From the repository root:

```bash
dotnet build Ostrakon.slnx
dotnet test tests/Ostrakon.Tests                           # the unit tests
dotnet test tests/Ostrakon.Tutorial.Tests                  # every lesson against its chapter
dotnet run --project samples/Ostrakon.Tutorial -- all      # run every tutorial lesson
```

| Folder | Content |
|---|---|
| `src` | The packages: `Ostrakon` (the core, with the file and console targets), `Ostrakon.OpenTelemetry`, and the projects of the next targets, empty placeholders until their version: `Ostrakon.Http`, `Ostrakon.Maui`, `Ostrakon.AzureTable`, `Ostrakon.Cosmos`, `Ostrakon.SqlServer`, `Ostrakon.PostgreSql`, `Ostrakon.MySql`, `Ostrakon.Sqlite` |
| `tests` | `Ostrakon.Tests`, the unit tests of the pipeline and the targets; `Ostrakon.Tutorial.Tests`, the output of every lesson checked against its chapter; `Ostrakon.IntegrationTests`, the remote targets against Azurite, the Cosmos emulator and Testcontainers |
| `samples` | `Ostrakon.Tutorial`, the runnable lessons of the [tutorial](docs/tutorial/README.md); [`MinimalApi`](samples/MinimalApi), `AddOstrakon()` in one line; [`CustomTarget`](samples/CustomTarget), a webhook target with a local receiver; [`MauiSample`](samples/MauiSample), a .NET MAUI app for Android and iOS logging to its data folder |
| `docs` | The [design document](docs/DESIGN.md), the [work plan](docs/ROADMAP.md), the [tutorial](docs/tutorial/README.md) and the reference pages |

## Releasing

Set `<Version>` in `Directory.Build.props`, then push a matching tag:

```bash
git tag v1.0.0
git push origin v1.0.0
```

The [NuGet](.github/workflows/nuget.yml) workflow runs the tests, packs every package under `src/` (placeholders are skipped), publishes them on nuget.org with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) and creates the GitHub release with the notes of [CHANGELOG.md](CHANGELOG.md). It can also be run by hand from Actions, optionally with a version. Setup is described at the top of the workflow file.

## Support

If Ostrakon saves you time, you can say thanks with a small donation. It is never required, but it helps me keep the project maintained and up to date.

[![Donate](https://img.shields.io/badge/donate-PayPal-00457C?style=flat-square&logo=paypal&logoColor=white)](https://paypal.me/fmazzant)

A star on GitHub, a bug report or a pull request help too. Thank you!

## License

[MIT](LICENSE) © Federico Mazzanti
