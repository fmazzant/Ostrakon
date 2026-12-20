# Changelog

All notable changes to the `Mafesoft.Logging.Ostrakon*` packages are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.1.0] - Unreleased

### Added

- `Mafesoft.Logging.Ostrakon.Http` (`ToHttp(url)`, `"Http"` key): POSTs each batch to a collection endpoint of your own
  as a JSON array of the entries, the same objects as the JSON Lines files, compressed with gzip, with optional headers
  such as an API key. A response other than 2xx gets the retries, circuit breaker and fallback of every target. No
  dependencies beyond `HttpClient`. ([#3](https://github.com/fmazzant/Ostrakon/issues/3))
- `Mafesoft.Logging.Ostrakon.Maui` (`UseMauiDefaults()`): the fallback files and the self-log in the app data folder,
  an offline buffer on disk for the remote targets (sent oldest first when the endpoint answers again, also at the next
  launch, capped at 5 MB with the low levels dropped first), a flush when the app goes to the background, and
  `AppVersion`, `Platform`, `OsVersion`, `DeviceModel` and an anonymous `SessionId` on every entry. Android and iOS.
  ([#4](https://github.com/fmazzant/Ostrakon/issues/4))
- The `Logging:Ostrakon` section is followed while the application runs (`reloadOnChange`): a key added, removed, set
  to `false` or with a changed setting turns its target on, off or replaces it, without a restart; the targets of the
  unchanged keys are kept, and a target turned off writes the entries it already received before it is disposed.
  ([#13](https://github.com/fmazzant/Ostrakon/issues/13))
- `OstrakonBuilder.WrapTargets`: wraps every target, of the code and of the configuration, in another one.
- `OstrakonConfiguration.RegisterSection`: a configuration key whose value can also be an object with the settings.
- Tutorial chapter 12, "Shipping logs to a server"; chapter 5 shows a change of the configuration at runtime.
- `samples/MauiSample` ships its logs with `UseMauiDefaults()` and `ToHttp`; `samples/MinimalApi` has the collection
  endpoint `POST /ingest`. ([#5](https://github.com/fmazzant/Ostrakon/issues/5))

## [1.0.1] - 2026-12-12

### Fixed

- `FileTarget`: the retention deleted also the files of another file target whose name starts with the same prefix
  and a dash, in the same folder (`app-audit-20261201.log` for the target `app`), with the retention of the wrong
  target. It now deletes only the files whose name has the form the target writes,
  `{FileName}-{yyyyMMdd}[-error|-warning|-info][_NNN]{extension}`. ([#15](https://github.com/fmazzant/Ostrakon/issues/15))

## [1.0.0] - 2026-12-05

### Added

- `Mafesoft.Logging.Ostrakon`: a `Microsoft.Extensions.Logging` provider with an asynchronous, batched pipeline and
  pluggable targets.
- `FileTarget` (`ToFile()`): JSON Lines or plain text files, one per day, rolled at the size limit, deleted after the
  retention period, shared for reading while the application runs. `SplitByLevel` writes separate error, warning
  and info files. ([#14](https://github.com/fmazzant/Ostrakon/issues/14))
- `OstrakonFormatters.JsonIndented` (`"Formatter": "JsonIndented"`): the JSON object of an entry indented, a field per
  line, with an empty line after it, in `.json` files; for reading, not for tools that expect JSON Lines.
- `ConsoleTarget` (`ToConsole()`).
- Zero-config `AddOstrakon()`: targets from the `Logging:Ostrakon` section of the configuration; `File` and `Console`
  also accept an object with their settings, `Formatter` included. Without the section, logs go to JSON Lines files
  in `./logs`.
- File fallback when a target fails, and a self-log for the library's own errors.
- TraceId/SpanId correlation.
- `Mafesoft.Logging.Ostrakon.OpenTelemetry` (`ToOpenTelemetry(endpoint)`, `"OpenTelemetry"` key): OTLP log export over
  gRPC or HTTP/protobuf, one request per batch, failed exports retried and sent to the fallback file. Without an
  endpoint (`ToOpenTelemetry()`, `"OpenTelemetry": true`) it reads the standard `OTEL_EXPORTER_OTLP_*` variables,
  so it works with the .NET Aspire dashboard out of the box. ([#1](https://github.com/fmazzant/Ostrakon/issues/1))
- Configuration keys of the official target packages work without code: Ostrakon loads the package the first time
  it meets its key.
