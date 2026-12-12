# Changelog

All notable changes to the `Mafesoft.Logging.Ostrakon*` packages are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
