# Mafesoft.Logging.Ostrakon.OpenTelemetry

[![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon.OpenTelemetry?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.OpenTelemetry)
[![Downloads](https://img.shields.io/nuget/dt/Mafesoft.Logging.Ostrakon.OpenTelemetry?style=flat-square&label=downloads)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.OpenTelemetry)
[![Build](https://img.shields.io/github/actions/workflow/status/fmazzant/Ostrakon/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/fmazzant/Ostrakon/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE)

The OpenTelemetry target for [Mafesoft.Logging.Ostrakon](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon):
exports the logs over OTLP, gRPC or HTTP/protobuf, to an OpenTelemetry Collector, the .NET Aspire dashboard or any
OTLP backend, one request per batch. Properties become attributes, and `TraceId` and `SpanId` link each log to its
trace. Without an endpoint it reads the standard `OTEL_*` variables, so a .NET Aspire project needs no settings.
Failed exports get the retries, circuit breaker and fallback file of every Ostrakon target.

Target framework: .NET 10.

## Quick start

```
dotnet add package Mafesoft.Logging.Ostrakon.OpenTelemetry
```

```c#
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToOpenTelemetry("http://collector:4317"));   // gRPC; port 4318 or /v1/logs for HTTP/protobuf
```

In a .NET Aspire project, the endpoint, protocol, API key and service name come from the AppHost:

```c#
builder.Logging.AddOstrakon(o => o.ToFile().ToOpenTelemetry());
```

Or from `appsettings.json`, without code: the package registers its key when Ostrakon meets it.

```json
"Logging": { "Ostrakon": { "File": true, "OpenTelemetry": "http://collector:4317" } }
```

## Links

- [Documentation](https://github.com/fmazzant/Ostrakon#readme)
- [OpenTelemetry target](https://github.com/fmazzant/Ostrakon/blob/main/docs/targets.md#opentelemetry): options and defaults
- [Tutorial: OpenTelemetry and .NET Aspire](https://github.com/fmazzant/Ostrakon/blob/main/docs/tutorial/11-opentelemetry-and-aspire.md)
- [Changelog](https://github.com/fmazzant/Ostrakon/blob/main/CHANGELOG.md)
- [Issues](https://github.com/fmazzant/Ostrakon/issues)

Licensed under the [MIT License](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE).
