# Mafesoft.Logging.Ostrakon.Maui

[![NuGet](https://img.shields.io/nuget/v/Mafesoft.Logging.Ostrakon.Maui?style=flat-square&label=nuget)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Maui)
[![Downloads](https://img.shields.io/nuget/dt/Mafesoft.Logging.Ostrakon.Maui?style=flat-square&label=downloads)](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon.Maui)
[![Build](https://img.shields.io/github/actions/workflow/status/fmazzant/Ostrakon/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/fmazzant/Ostrakon/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE)

.NET MAUI support for [Mafesoft.Logging.Ostrakon](https://www.nuget.org/packages/Mafesoft.Logging.Ostrakon), for apps
on Android and iOS. `UseMauiDefaults()`:

- puts the fallback files and the self-log in the app data folder, since the application folder is read-only;
- keeps the batches of the remote targets in an **offline buffer** on disk while the phone has no network, capped at
  5 MB, and sends them oldest first when the endpoint answers again, also at the next launch;
- flushes the logs when the app goes to the background, before the system suspends or kills it;
- adds `AppVersion`, `Platform`, `OsVersion`, `DeviceModel` and an anonymous `SessionId` to every entry.

Target framework: .NET 10 (the cross-platform API of MAUI: the app brings its Android and iOS implementation).

## Quick start

```
dotnet add package Mafesoft.Logging.Ostrakon.Maui
dotnet add package Mafesoft.Logging.Ostrakon.Http
```

```c#
builder.Logging.AddOstrakon(o => o
    .UseMauiDefaults()
    .ToHttp("https://logs.example.com/ingest", h => h.Headers["X-Api-Key"] = "..."));
```

Never put the connection string of a database in an app: send the logs to an endpoint of your own (`ToHttp`) or to a
collector (`ToOpenTelemetry`), and let the server write to the databases.

## Links

- [Documentation](https://github.com/fmazzant/Ostrakon#readme)
- [.NET MAUI](https://github.com/fmazzant/Ostrakon/blob/main/docs/maui.md): options and the rules for client apps
- [Sample app](https://github.com/fmazzant/Ostrakon/tree/main/samples/MauiSample)
- [Changelog](https://github.com/fmazzant/Ostrakon/blob/main/CHANGELOG.md)
- [Issues](https://github.com/fmazzant/Ostrakon/issues)

Licensed under the [MIT License](https://github.com/fmazzant/Ostrakon/blob/main/LICENSE).
