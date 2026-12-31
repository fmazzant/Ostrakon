# Mafesoft.Logging.Ostrakon

[![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon)
[![Downloads](https://img.shields.io/nuget/dt/Mafesoft.Logging.Ostrakon?style=flat-square&label=downloads)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon)
[![Build](https://img.shields.io/github/actions/workflow/status/fmazzant/Ostrakon/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/fmazzant/Ostrakon/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE)

Simple, near-zero-config logging for .NET: a `Microsoft.Extensions.Logging` provider with an asynchronous, batched
pipeline and pluggable targets. The application keeps logging with `ILogger<T>`; Ostrakon writes the entries in the
background, with retries, a circuit breaker and a fallback file for every target. Levels come from the standard
`Logging:LogLevel`, targets from `Logging:Ostrakon` next to it. Includes the file target (JSON Lines, indented JSON or plain text, a
file a day, size limit, retention, a file per group of levels) and the console target. Native AOT and trimming ready.

Target framework: .NET 10.

## Quick start

```
dotnet add package Mafesoft.Logging.Ostrakon
```

```c#
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddOstrakon();   // JSON Lines files in ./logs, one a day, kept 7 days
```

Choose the targets in code:

```c#
builder.Logging.AddOstrakon(o => o
    .ToFile(f => { f.Path = "D:/logs"; f.RetainDays = 30; })
    .ToConsole(minLevel: LogLevel.Warning));
```

Or in `appsettings.json`, where each key turns on a target:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information" },
    "Ostrakon": {
      "File": { "Path": "D:/logs", "Formatter": "PlainText" },
      "Console": true
    }
  }
}
```

To export the logs over OTLP, to an OpenTelemetry Collector or the .NET Aspire dashboard, add
[Mafesoft.Logging.Ostrakon.OpenTelemetry](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.OpenTelemetry);
to POST them to an endpoint of your own,
[Mafesoft.Logging.Ostrakon.Http](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Http); in a .NET MAUI app,
[Mafesoft.Logging.Ostrakon.Maui](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Maui).

## Links

- [Documentation](https://github.com/fmazzant/Ostrakon#readme)
- [Tutorial](https://github.com/fmazzant/Ostrakon/blob/main/docs/tutorial/README.md), with runnable lessons
- [Configuration](https://github.com/fmazzant/Ostrakon/blob/main/docs/configuration.md) and
  [extending Ostrakon](https://github.com/fmazzant/Ostrakon/blob/main/docs/extending.md) with targets, enrichers and formatters
- [Changelog](https://github.com/fmazzant/Ostrakon/blob/main/CHANGELOG.md)
- [Issues](https://github.com/fmazzant/Ostrakon/issues)

Licensed under the [MIT License](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE).
