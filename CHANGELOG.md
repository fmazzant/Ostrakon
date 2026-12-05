# Changelog

All notable changes to the `Mafesoft.Logging.Ostrakon*` packages are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - Unreleased

### Added

- `Mafesoft.Logging.Ostrakon`: a `Microsoft.Extensions.Logging` provider with an asynchronous, batched pipeline and
  pluggable targets.
- `FileTarget` (`ToFile()`): JSON Lines or plain text files, one per day, rolled at the size limit, deleted after the
  retention period, shared for reading while the application runs.
- `ConsoleTarget` (`ToConsole()`).
- Zero-config `AddOstrakon()`: targets from the `Logging:Ostrakon` section of the configuration; `File` and `Console`
  also accept an object with their settings, `Formatter` included. Without the section, logs go to JSON Lines files
  in `./logs`.
- File fallback when a target fails, and a self-log for the library's own errors.
- TraceId/SpanId correlation.
- `Mafesoft.Logging.Ostrakon.OpenTelemetry` (`ToOpenTelemetry(endpoint)`): OTLP log export.
  ([#1](https://github.com/fmazzant/Ostrakon/issues/1))
