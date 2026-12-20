# Mafesoft.Logging.Ostrakon.Http

[![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon.Http?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Http)
[![Downloads](https://img.shields.io/nuget/dt/Mafesoft.Logging.Ostrakon.Http?style=flat-square&label=downloads)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Http)
[![Build](https://img.shields.io/github/actions/workflow/status/fmazzant/Ostrakon/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/fmazzant/Ostrakon/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE)

The HTTP target for [Mafesoft.Logging.Ostrakon](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon):
POSTs the logs to a collection endpoint of your own, one request per batch, as a JSON array compressed with gzip, with
optional headers such as an API key. Each element is the JSON object of the Ostrakon log files, so the server reads
them with any JSON parser. No dependencies beyond `HttpClient`. Failed requests get the retries, circuit breaker and
fallback file of every Ostrakon target.

Target framework: .NET 10.

## Quick start

```
dotnet add package Mafesoft.Logging.Ostrakon.Http
```

```c#
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToHttp("https://logs.example.com/ingest", h => h.Headers["X-Api-Key"] = apiKey));
```

Or from `appsettings.json`, without code: the package registers its key when Ostrakon meets it.

```json
"Logging": {
  "Ostrakon": {
    "File": true,
    "Http": { "Url": "https://logs.example.com/ingest", "Headers": { "X-Api-Key": "..." } }
  }
}
```

## Links

- [Documentation](https://github.com/fmazzant/Ostrakon#readme)
- [HTTP target](https://github.com/fmazzant/Ostrakon/blob/main/docs/targets.md#http): options, defaults and the endpoint on the server
- [Tutorial: shipping logs to a server](https://github.com/fmazzant/Ostrakon/blob/main/docs/tutorial/12-shipping-logs-to-a-server.md)
- [Changelog](https://github.com/fmazzant/Ostrakon/blob/main/CHANGELOG.md)
- [Issues](https://github.com/fmazzant/Ostrakon/issues)

Licensed under the [MIT License](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE).
