# Configuration

Reference · [Design document](DESIGN.md#configuration) · Tutorial: [levels and filters](tutorial/02-levels-and-filters.md), [the log files](tutorial/04-the-log-files.md), [from appsettings.json](tutorial/05-from-appsettings.md), [batches, flush and shutdown](tutorial/06-batches-flush-and-shutdown.md)

Ostrakon is configured in one of two ways: in code with `AddOstrakon(o => ...)`, or from the `Logging:Ostrakon` section of the configuration with `AddOstrakon()`. Both can be combined: later calls add to the same builder.

Log levels never belong to Ostrakon: they come from the standard `Logging:LogLevel` section, like for every other provider.

## Zero configuration

```csharp
builder.Logging.AddOstrakon();
```

Without a `Logging:Ostrakon` section, logs go to JSON Lines files in `./logs`, rolled daily or at 10 MB and kept for 7 days. Relative paths are resolved against the application's base directory, not the current directory, so services and scheduled tasks don't write into a system folder.

## In code

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToConsole(minLevel: LogLevel.Warning));
```

Every `To...` method accepts an optional `minLevel`: only entries at that level or above reach the target. It filters on top of `Logging:LogLevel`, it does not replace it.

### File target

| Option | Default | Description |
|---|---|---|
| `Path` | `logs` | Folder of the files; relative to the application's base directory |
| `FileName` | application name | First part of the file names: `{FileName}-{yyyyMMdd}.jsonl` |
| `FileExtension` | `.jsonl` for JSON Lines, `.json` for indented JSON, `.log` otherwise | |
| `RetainDays` | 7 | Older files are deleted; zero or less keeps every file |
| `MaxFileSizeBytes` | 10 MB | A new file is started when the current one would exceed it; zero or less: no limit |
| `SplitByLevel` | `false` | One file per group of levels: `{FileName}-{yyyyMMdd}-error` (Error, Critical), `-warning` (Warning), `-info` (Information, Debug, Trace); each rolled and retained on its own |
| `Formatter` | `OstrakonFormatters.JsonLines` | Or `OstrakonFormatters.PlainText`, `OstrakonFormatters.JsonIndented` (a field per line, not JSON Lines), or your own |

```csharp
o.ToFile(f => { f.Path = "D:/logs"; f.RetainDays = 30; });
o.ToFile(f => f.SplitByLevel = true);   // app-20261205-error.jsonl, -warning.jsonl, -info.jsonl
```

### Console target

| Option | Default | Description |
|---|---|---|
| `Formatter` | `OstrakonFormatters.PlainText` | Readable single-line entries; `JsonLines` for log collectors |

## From appsettings.json

When `AddOstrakon()` is called without arguments, Ostrakon reads the `Logging:Ostrakon` section, the same place where the built-in providers keep their settings (`Logging:Console`, `Logging:EventLog`). Each key turns on a target, and its value is that target's only required parameter. `File` and `Console` also accept an object with their settings, `Formatter` included.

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

| Key | Value | Same as |
|---|---|---|
| `File` | `true`, the folder of the files, or an object with the [file settings](#file-target) | `ToFile()`, `ToFile(f => f.Path = value)`, `ToFile(f => ...)` |
| `Console` | `true`, or an object with the [console settings](#console-target) | `ToConsole()`, `ToConsole(c => ...)` |

The object form takes the same names as the options in code. `Formatter` is `JsonLines`, `JsonIndented` or `PlainText`:

```json
{
  "Logging": {
    "Ostrakon": {
      "File": {
        "Path": "D:/logs",
        "Formatter": "PlainText",
        "RetainDays": 30,
        "SplitByLevel": true,
        "MaxFileSizeBytes": 52428800
      },
      "Console": { "Formatter": "JsonLines" }
    }
  }
}
```

With `"Formatter": "PlainText"` the files get the `.log` extension, with `"JsonIndented"` the `.json` extension, unless `FileExtension` says otherwise. A setting with an unknown name or an invalid value keeps its default and is reported in the self-log. A custom formatter can only be set in code.

A key set to `false` is skipped. Unknown keys and keys without a value are ignored and reported in the [self-log](DESIGN.md#reliability). Target packages register their own key (for example `"OpenTelemetry": "http://collector:4317"`, or `"Http"` with a URL or an object with its settings), see [Targets](targets.md).

`LogLevel` inside the section keeps its standard meaning: level filters for Ostrakon only. For example, `"Ostrakon": { "LogLevel": { "Default": "Warning" }, ... }` keeps Information entries out of Ostrakon's targets while other providers still get them.

## Changes while the application runs

The `Logging:Ostrakon` section is followed while the application runs: with `reloadOnChange`, the default of `WebApplication.CreateBuilder` and `Host.CreateApplicationBuilder` for `appsettings.json`, a change to the file applies without a restart.

- **A key added** turns its target on; **a key removed or set to `false`** turns it off.
- **A changed setting**, such as `File:Path`, `File:SplitByLevel` or the `Formatter`, replaces the target with one that has the new settings.
- **A key that did not change** keeps its target as it is.
- **The level filters**, `Logging:LogLevel` and `Logging:Ostrakon:LogLevel`, reload through Microsoft.Extensions.Logging, as for every provider.

A target turned off or replaced writes the entries it already received, flushes and is disposed: nothing queued is lost. The entries logged after the change go to the new targets, which start once the old ones are done. The targets added in code, the pipeline options (`Configure`) and the enrichers do not change with the configuration. A mistake in the new configuration is reported in the self-log, as at startup.

## Pipeline options

The defaults suit most applications; change them with `Configure`:

```csharp
builder.Logging.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = "/var/log/myapp/fallback")
    .ToFile());
```

| Option | Default | Description |
|---|---|---|
| `BatchSize` | 100 | Maximum entries per batch |
| `BatchInterval` | 2 s | Maximum time an entry waits before its batch is sent |
| `QueueCapacity` | 10,000 | Entries held in memory; see [queue full](DESIGN.md#defaults) |
| `TargetBufferCapacity` | 100 | Batches each target can hold while busy; beyond it, batches go to the fallback file |
| `RetryAttempts` | 3 | Retries after a failed write |
| `RetryBaseDelay` | 500 ms | Delay before the first retry; it doubles at each attempt |
| `CircuitBreakerThreshold` | 5 | Consecutive failed batches that open a target's circuit |
| `CircuitBreakerDuration` | 30 s | How long an open circuit sends batches straight to the fallback file |
| `FallbackPath` | `logs/fallback` | Batches that could not be written, and Ostrakon's own errors |
| `ShutdownTimeout` | 5 s | How long shutdown waits for pending entries |
