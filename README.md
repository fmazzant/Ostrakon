# Ostrakon

[![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon)
[![Downloads](https://img.shields.io/nuget/dt/Mafesoft.Logging.Ostrakon?style=flat-square&label=downloads)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon)
[![Build](https://img.shields.io/github/actions/workflow/status/fmazzant/Ostrakon/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/fmazzant/Ostrakon/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](LICENSE)
[![CodeQL](https://img.shields.io/github/actions/workflow/status/fmazzant/Ostrakon/codeql.yml?branch=main&style=flat-square&label=codeql)](https://github.com/fmazzant/Ostrakon/actions/workflows/codeql.yml)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)](#packages)

**Ostrakon** is a simple, near-zero-config logging library for .NET. It plugs straight into
`Microsoft.Extensions.Logging` and writes to files, the console, OpenTelemetry and HTTP endpoints through pluggable
**targets**.
One line, `builder.Logging.AddOstrakon()`, is enough to start; where the logs go is decided in `appsettings.json`,
next to the levels, never in the code that logs. It aims to be a modern alternative to Serilog and NLog, with a
fraction of the setup.

> *Ostraka were the pottery shards on which the ancient Greeks wrote accounts, receipts and notes: simple records,
> written on whatever medium was at hand. Ostrakon starts from the same idea.*

The changes of every release are listed in the [CHANGELOG](CHANGELOG.md). To report a security problem, read the
[security policy](SECURITY.md).

If Ostrakon is useful to you, consider [supporting the project](#support). ☕

## Table of contents

- [Why Ostrakon](#why-ostrakon)
- [Comparison with the alternatives](#comparison-with-the-alternatives)
- [Features](#features)
- [Packages](#packages)
- [Installation](#installation)
- [Quick start](#quick-start)
- [Configuration](#configuration)
- [How it works](#how-it-works)
- [OpenTelemetry and .NET Aspire](#opentelemetry-and-net-aspire)
- [Shipping logs to a server](#shipping-logs-to-a-server)
- [Extending Ostrakon](#extending-ostrakon)
- [.NET MAUI](#net-maui)
- [Documentation](#documentation)
- [Build and test](#build-and-test)
- [Contributing](#contributing)
- [Support](#support)
- [License](#license)

## Why Ostrakon

Serilog and NLog were born before .NET had a logging system of its own, and they still show it: a second logger and a
second configuration model next to the standard one. Ostrakon starts from `Microsoft.Extensions.Logging` (MEL) and
covers the same scenarios with far less configuration:

- **A provider of the standard logging.** Application code keeps using `ILogger<T>` and never depends on Ostrakon.
- **Conventions over configuration.** Every target works with its defaults; you only supply what is essential, such
  as an endpoint.
- **No duplicated configuration.** Log levels come from the standard `Logging:LogLevel` section, and targets from
  `Logging:Ostrakon` next to it. Ostrakon has no filtering system of its own.
- **One main extension point.** Writing a new target means implementing one method.
- **Never slow the application down.** Writes are asynchronous and batched, and targets are isolated from each other.

## Comparison with the alternatives

| | Typical approach (Serilog / NLog) | Ostrakon |
|---|---|---|
| Integration | Own logger, bridged to MEL | A plain MEL `ILoggerProvider` |
| Levels and filters | Own configuration (MinimumLevel, overrides, rules) | Only the standard `Logging:LogLevel` |
| Target configuration | Many options per target, often in a dedicated format | One required parameter, everything else defaults |
| New target | Library-specific interfaces and conventions | One method: `WriteAsync(batch)` |
| Remote reliability | Depends on each target | Same retry, circuit breaker and fallback for every target |

## Features

| Feature | Description |
|---|---|
| Zero configuration | `AddOstrakon()` alone writes JSON Lines files in `./logs`, next to the application, one a day, kept 7 days. See [Quick start](#quick-start) |
| Configuration in `appsettings.json` | Each key of `Logging:Ostrakon` turns on a target, its value the one required parameter; code and configuration together; changes applied while the application runs. See [Configuration](#configuration) |
| Standard levels | `Logging:LogLevel` as for every provider, `Logging:Ostrakon:LogLevel` for Ostrakon only, a `minLevel` per target. See [tutorial chapter 2](docs/tutorial/02-levels-and-filters.md) |
| Structured entries | Message, template, arguments as typed properties, scopes, the whole exception, event ids, `[LoggerMessage]`. See [chapter 3](docs/tutorial/03-what-an-entry-carries.md) |
| Log files | JSON Lines, indented JSON or plain text, a file a day, a new one at the size limit, old files deleted, a file per group of levels, readable while written. See [chapter 4](docs/tutorial/04-the-log-files.md) |
| Asynchronous and batched | Only building the entry runs on the calling thread; batches of 100 entries or 2 seconds; a flush at shutdown. See [How it works](#how-it-works) |
| Reliability for every target | Retries with backoff, circuit breaker, a fallback file, targets isolated from each other, a self-log for Ostrakon's own errors. See [chapter 7](docs/tutorial/07-when-a-target-fails.md) |
| Trace correlation | `TraceId` and `SpanId` from `Activity.Current` on every entry. See [chapter 10](docs/tutorial/10-traces-and-spans.md) |
| OpenTelemetry and .NET Aspire | OTLP over gRPC or HTTP/protobuf, the endpoint from the `OTEL_*` variables. See [OpenTelemetry and .NET Aspire](#opentelemetry-and-net-aspire) |
| HTTP endpoints | One `POST` per batch, a gzip-compressed JSON array, an API key in a header, to an endpoint of your own. See [Shipping logs to a server](#shipping-logs-to-a-server) |
| .NET MAUI | `UseMauiDefaults()`: an offline buffer on disk, a flush when the app goes to the background, the device on every entry. See [.NET MAUI](#net-maui) |
| Extensible | Targets, enrichers and formatters, each one small interface. See [Extending Ostrakon](#extending-ostrakon) |
| Native AOT and trimming | No reflection in the core; configuration keys from an explicit registry. See the [design document](docs/DESIGN.md#reliability) |

## Packages

The core package has no dependencies beyond `Microsoft.Extensions.*`. Each remote target is a separate package, so you
only download what you use. All the packages target `net10.0` and share the same version, shown by the NuGet badges;
"Since" is the version that introduced each package.

<!-- markdownlint-disable MD013 -->
| Package | Method | Config key | NuGet | Since |
|---|---|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | `File`, `Console` | [![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon) | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)`, `ToOpenTelemetry()` | `OpenTelemetry` | [![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon.OpenTelemetry?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.OpenTelemetry) | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | `Http` | [![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon.Http?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Http) | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | | [![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon.Maui?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Maui) | 1.1.0 |
<!-- markdownlint-enable MD013 -->

Defaults, dependencies and configuration keys of each package are in [Targets](docs/targets.md).

## Installation

```shell
dotnet add package Mafesoft.Logging.Ostrakon
```

With the OpenTelemetry target:

```shell
dotnet add package Mafesoft.Logging.Ostrakon.OpenTelemetry
```

With the HTTP target:

```shell
dotnet add package Mafesoft.Logging.Ostrakon.Http
```

In a .NET MAUI app:

```shell
dotnet add package Mafesoft.Logging.Ostrakon.Maui
```

## Quick start

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddOstrakon();
```

One line. Logs go to JSON Lines files in `./logs`, rolled daily or at 10 MB and kept for 7 days. Relative paths are
resolved against the application's base directory, not the current directory, so services and scheduled tasks don't
write into a system folder. The application keeps logging with `ILogger<T>`:

```csharp
public class OrderService(ILogger<OrderService> logger)
{
    public void Create(int orderId, string customer)
        => logger.LogInformation("Order {OrderId} created for {Customer}", orderId, customer);
}
```

```json
{"timestamp":"2026-12-05T12:45:01.1234567+00:00","level":"Information","category":"MyApp.OrderService","message":"Order 42 created for Anna","template":"Order {OrderId} created for {Customer}","properties":{"OrderId":42,"Customer":"Anna","MachineName":"WEB01","Application":"MyApp"}}
```

## Configuration

Pick the targets in code, with optional settings local to each target:

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile(f => { f.Path = "D:/logs"; f.RetainDays = 30; })
    .ToConsole(minLevel: LogLevel.Warning));
```

Or from `appsettings.json`, without touching code. Ostrakon reads `Logging:Ostrakon`, the same place where the built-in
providers keep their settings; each key turns on a target, and its value is that target's only required parameter:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
    "Ostrakon": {
      "File": { "Path": "D:/logs", "Formatter": "PlainText", "SplitByLevel": true },
      "Console": true,
      "OpenTelemetry": "http://collector:4317"
    }
  }
}
```

`File` and `Console` accept `true`, or an object with their settings; `false` switches a target off. The key of a
target package works without code: Ostrakon loads `Mafesoft.Logging.Ostrakon.{Key}` the first time it meets the key.
A wrong key or value does not stop the application: it is ignored and reported in the self-log. With `reloadOnChange`,
the default of the .NET hosts, a change to the section turns targets on, off or changes them without a restart. Every option is in
[Configuration](docs/configuration.md); the tutorial walks through it in [chapter 5](docs/tutorial/05-from-appsettings.md).

## How it works

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      in-memory queue,    batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

Only building the entry runs on the calling thread; everything else is asynchronous. Each target has its own buffer,
retry policy and circuit breaker: if one goes down, the others keep writing, and batches that cannot be delivered go
to a fallback file. When the queue fills up, Trace and Debug go first, Warning and above are never dropped. Stopping
the host writes what is pending. See the [design document](docs/DESIGN.md#architecture) and
[chapters 6 and 7](docs/tutorial/06-batches-flush-and-shutdown.md) of the tutorial.

## OpenTelemetry and .NET Aspire

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToOpenTelemetry("http://collector:4317"));
```

The logs go over OTLP (gRPC, or HTTP/protobuf on port 4318) to an OpenTelemetry Collector or any OTLP backend, one
request per batch, with `TraceId` and `SpanId` linking each log to its trace. Without an endpoint,
`ToOpenTelemetry()` or `"OpenTelemetry": true` reads the standard `OTEL_*` variables that a .NET Aspire AppHost gives
its projects: the logs appear in the dashboard with no settings. See [Targets](docs/targets.md#opentelemetry) and
[chapter 11](docs/tutorial/11-opentelemetry-and-aspire.md).

## Shipping logs to a server

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToHttp("https://logs.example.com/ingest", h => h.Headers["X-Api-Key"] = apiKey));
```

Each batch is one `POST` to an endpoint of your own: a JSON array of the same objects as the JSON Lines files,
compressed with gzip, with the headers you choose. The server decides where the logs go; in ASP.NET Core the endpoint
is a few lines of Minimal API. From `appsettings.json`: `"Http": "https://logs.example.com/ingest"`, or an object with
`Url` and `Headers`. See [Targets](docs/targets.md#http) and [chapter 12](docs/tutorial/12-shipping-logs-to-a-server.md).

## Extending Ostrakon

A new target is one method:

```csharp
public interface IOstrakonTarget
{
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}

builder.Logging.AddOstrakon(o => o.ToFile().To(new MyTarget(), LogLevel.Error));
```

Batching, retries, circuit breaking and fallback come for free. Enrichers add data to every entry and formatters change
the text format. See [Extending Ostrakon](docs/extending.md), [chapters 8 and 9](docs/tutorial/08-a-target-of-your-own.md)
of the tutorial and the runnable [`samples/CustomTarget`](samples/CustomTarget).

## .NET MAUI

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app:

```csharp
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()
    .ToHttp("https://logs.example.com/ingest", h => h.Headers["X-Api-Key"] = apiKey));
```

`UseMauiDefaults()` moves Ostrakon's files to the app data folder, keeps the batches of the remote targets in an
offline buffer on disk while the phone has no network, flushes when the app goes to the background and adds the
device and an anonymous session id to every entry. See [.NET MAUI](docs/maui.md) and
[`samples/MauiSample`](samples/MauiSample).

## Documentation

| Document | What it is |
|---|---|
| [Tutorial](docs/tutorial/README.md) | 12 chapters, from the first log to OpenTelemetry and HTTP, each with a runnable lesson whose output is tested |
| [Design document](docs/DESIGN.md) | Goals, architecture, data model, configuration, defaults and their reasons, reliability, extension points, targets |
| [Configuration](docs/configuration.md) | `AddOstrakon()` in code and from `appsettings.json`, the File and Console options, the pipeline options |
| [Targets](docs/targets.md) | Every target package, its defaults and dependencies |
| [Extending Ostrakon](docs/extending.md) | Targets, enrichers, formatters, wrappers, publishing a target package |
| [.NET MAUI](docs/maui.md) | Logging from client apps: `UseMauiDefaults()`, the offline buffer, the rules for clients |

## Build and test

Requires the .NET 10 SDK (pinned in `global.json`) and, for `samples/MauiSample` only, the .NET MAUI workload.

```shell
dotnet build Ostrakon.slnx
dotnet test tests/Ostrakon.Tests                        # the unit tests
dotnet test tests/Ostrakon.Tutorial.Tests               # every tutorial lesson against its chapter
dotnet run --project samples/Ostrakon.Tutorial -- all   # run the tutorial lessons
```

| Folder | Content |
|---|---|
| `src` | `Ostrakon` (the core, with the file and console targets), `Ostrakon.OpenTelemetry`, `Ostrakon.Http`, `Ostrakon.Maui`, and the projects of targets not released yet, empty placeholders that are not packed |
| `tests` | `Ostrakon.Tests`, the unit tests; `Ostrakon.Tutorial.Tests`, the output of every lesson checked against its chapter; `Ostrakon.IntegrationTests`, an empty project with no tests yet, only built by CI |
| `samples` | `Ostrakon.Tutorial`, the lessons of the tutorial; [`MinimalApi`](samples/MinimalApi), `AddOstrakon()` in one line and a collection endpoint for `ToHttp`; [`CustomTarget`](samples/CustomTarget), a webhook target; [`MauiSample`](samples/MauiSample), a .NET MAUI app for Android and iOS with `UseMauiDefaults()` and `ToHttp` |
| `docs` | The tutorial, the design document and the reference pages |

Projects use short names (`Ostrakon`, `Ostrakon.OpenTelemetry`, ...); the assemblies, root namespaces and NuGet packages are
named `Mafesoft.Logging.Ostrakon`, `Mafesoft.Logging.Ostrakon.OpenTelemetry`, and so on.

See [CONTRIBUTING.md](CONTRIBUTING.md) for the build settings, the CI and the release steps.

## Contributing

Bug reports, ideas and pull requests are welcome: open an [issue](https://github.com/fmazzant/Ostrakon/issues) first
and read [CONTRIBUTING.md](CONTRIBUTING.md). For security problems read [SECURITY.md](SECURITY.md).

## Support

If Ostrakon saves you time, you can say thanks with a small donation. It is never required, but it helps me keep the project maintained and up to date.

[![Donate](https://img.shields.io/badge/donate-PayPal-00457C?style=flat-square&logo=paypal&logoColor=white)](https://paypal.me/fmazzant)

A star on GitHub, a bug report or a pull request help too. Thank you!

## License

Licensed under the [MIT License](LICENSE). Copyright (c) 2026 Federico Mazzanti.
