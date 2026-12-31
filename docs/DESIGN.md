# Ostrakon: design document

Author: Federico Mazzanti

## Summary

Ostrakon is a simple, near-zero-config logging library for .NET. It is a provider of `Microsoft.Extensions.Logging` (MEL) with an asynchronous, batched pipeline and pluggable **targets**: files, the console, OpenTelemetry and HTTP endpoints. The name comes from the *ostraka*, the pottery shards on which the ancient Greeks wrote accounts, receipts and notes: simple records, written on whatever medium was at hand.

The main decisions:

- **A provider of the standard logging, not a logger of its own.** Application code logs with `ILogger<T>` and never depends on Ostrakon.
- **No duplicated configuration.** Levels come from the standard `Logging:LogLevel`; targets from `Logging:Ostrakon`, next to it. Ostrakon has no filtering system of its own.
- **Conventions over configuration.** Every target works with its defaults and has one required parameter, such as an endpoint.
- **One main extension point.** A new target is one method, `WriteAsync(batch)`; batches, retries, circuit breaker and fallback come with it.
- **Never slow the application down.** Only building the entry runs on the thread that logs; targets write in the background, isolated from each other.

Technical names: assemblies, root namespaces and NuGet packages `Mafesoft.Logging.Ostrakon.*` (projects and folders keep the short name, such as `Ostrakon.OpenTelemetry`); the public API of the core is in the namespace `Mafesoft.Logging.Ostrakon`, and `AddOstrakon` in `Microsoft.Extensions.Logging`, next to the other providers.

## Goals and principles

Serilog and NLog were born before .NET had a logging system of its own, and they still show it: a second logger and a second configuration model next to the standard one. Ostrakon starts from MEL and covers the same scenarios with far less configuration.

| | Typical approach (Serilog / NLog) | Ostrakon |
|---|---|---|
| Integration | Own logger, bridged to MEL | A plain MEL `ILoggerProvider` |
| Levels and filters | Own configuration (MinimumLevel, overrides, rules) | Only the standard `Logging:LogLevel` |
| Target configuration | Many options per target, often in a dedicated format | One required parameter, everything else defaults |
| New target | Library-specific interfaces and conventions | One method: `WriteAsync(batch)` |
| Remote reliability | Depends on each target | Same retry, circuit breaker and fallback for every target |

Four rules follow, and every design choice below is checked against them:

1. **The application never knows.** Adding, removing or changing Ostrakon changes the configuration, never a line that logs.
2. **The defaults are the interface.** They must suit most applications untouched; a setting that everybody changes is a wrong default.
3. **Logging never breaks the application.** A target down, a wrong configuration, a full queue: the application goes on, and what went wrong is written somewhere a person can read.
4. **Nothing is lost silently.** What a target cannot write goes to the fallback file; what Ostrakon must drop is counted and reported.

## Architecture

A log message goes through five stages. Only the first runs on the calling thread.

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      in-memory queue,    batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

| Component | Responsibility |
|---|---|
| `OstrakonLoggerProvider` | Implements `ILoggerProvider` and `ISupportExternalScope`, alias `Ostrakon`. The only contact point with MEL; reads `Logging:Ostrakon` and builds the pipeline. |
| `OstrakonLogger` | Turns a log call into an immutable `LogEntry`, applies the scopes and the enrichers, and enqueues it. The only part that runs on the calling thread. |
| `OstrakonQueue` | A channel with a capacity limit. When it fills up it drops the low levels first, never `Warning` or above. |
| `Dispatcher` | A background loop that forms batches (100 entries or 2 seconds) and hands each to every runner. |
| `TargetRunner` | Wraps one target with its own buffer, exponential retry, a circuit breaker and the file fallback. |
| `IOstrakonTarget` | The write contract: the only thing a new target implements. |

The pipeline starts with the **first entry**, not when the provider is created: the provider is built while the logger factory is being resolved, and a target factory may need services that themselves depend on logging (such as `HttpClient`). At the first entry the factory exists, and the service provider is certainly alive, even in an application that logs once and exits.

The tutorial follows an entry through the pipeline in [chapter 6](tutorial/06-batches-flush-and-shutdown.md).

## Data model

Every target receives the same object, already enriched and ready to serialize:

```csharp
public sealed record LogEntry(
    DateTimeOffset Timestamp,       // UTC
    LogLevel       Level,
    string         Category,        // e.g. "MyApp.Orders.OrderService"
    EventId        EventId,
    string         Message,         // already formatted
    string?        Template,        // e.g. "Order {OrderId} created"
    IReadOnlyDictionary<string, object?> Properties,  // message arguments, scopes, enrichers
    string?        Exception,       // exception.ToString()
    string?        TraceId,         // from Activity.Current
    string?        SpanId);
```

- **Properties keep their type.** A number stays a number, so a target that stores types (JSON, a `jsonb` column, OTLP attributes) can query it as one.
- **The closest to the call wins.** Scopes are applied from the outermost to the innermost, then the message arguments, then the enrichers with `Add`, which never replaces. A text scope (not a list of pairs) is kept in the property `Scope`.
- **The exception is text.** A target on another machine cannot use a .NET object, and the stack trace is what a person needs.
- **Trace context is a field, not a property**, because every target that knows traces (OTLP, the JSON of the files and of the HTTP target) stores it apart.

Built-in enrichers, after the user's ones:

| Property | Value |
|---|---|
| `TraceId`, `SpanId` | From `Activity.Current`: W3C ids, or the root and full ids of the hierarchical format |
| `MachineName` | `Environment.MachineName` |
| `Application` | The host's application name, or the entry assembly's name without a host |
| `Environment` | `IHostEnvironment.EnvironmentName`, when there is a host |

## Configuration

### In code

`AddOstrakon(o => ...)` on `ILoggingBuilder`. `OstrakonBuilder` has three `To` overloads (an instance, `To<T>()` from the container, a factory), each with a `minLevel`; `Enrich` and `Enrich<T>()`; `Configure` for the pipeline options. Every `To...` method of a target package is an extension built on `To`. `AddOstrakon` may be called more than once: every call adds to the same builder, so configuration and code combine.

### From `Logging:Ostrakon`

`AddOstrakon()` reads `Logging:Ostrakon` through MEL's `ILoggerProviderConfiguration<OstrakonLoggerProvider>`, as the built-in providers read their sections: it follows the `Logging` section wherever the application takes it from. Each key turns on a target, and its value is the target's **one required parameter**; `File` and `Console` also accept an object with their settings. `LogLevel` inside the section keeps its standard meaning. Without the section, the files of the defaults are written.

Keys come from an **explicit registry**, `OstrakonConfiguration.RegisterKey`, not from reflection or the configuration binder, so the configuration works with trimming and Native AOT. The settings of `File` and `Console` are read one by one for the same reason.

An official target package registers its key in a **module initializer**, and Ostrakon loads `Mafesoft.Logging.Ostrakon.{Key}` by name the first time it meets a key it does not know: the configuration alone turns the target on. With Native AOT, an assembly cannot be loaded by name: there the application calls the package's `To...` method in code.

The section is read when the provider is created, after the service container is built: what a key does can add targets, not register services.

### Reload

The provider follows the **reload token** of its section, so a file read with `reloadOnChange` (the default of the .NET hosts) changes the targets while the application runs, without a restart. The section is read again key by key, and each key gets a **signature**, its name and every setting under it: a key whose signature did not change keeps its targets; the targets of a key removed, set to `false` or changed are replaced. The change is a marker written in the queue, so the dispatcher applies it at an exact point: the entries queued before it go to the old targets, those after it to the new ones. The old targets write what they were given, flush and are disposed, and the new ones start after them, so a file target replaced by another never writes the same file at once with it; shutdown waits for them too. The targets of the code, the pipeline options and the enrichers never change; the level filters already reload through MEL.

### Mistakes

A key nobody knows, a key without a value, a setting with an unknown name or a value that does not parse are **ignored, the default kept, and reported in the self-log**. The configuration is often edited by hand on a server: a typo must not keep the application from starting.

## Defaults

The defaults are the real interface of the library. All of them can be changed with `Configure`; the reference is in [Configuration](configuration.md#pipeline-options).

| Setting | Default | Reason |
|---|---|---|
| Minimum level | Whatever `Logging:LogLevel` says | No duplicated configuration |
| Targets | JSON Lines files in `./logs` | Works with no configuration at all |
| Batch size | 100 entries or 2 seconds | Few round trips to remote services; a quiet entry waits little |
| Queue capacity | 10,000 entries | Absorbs spikes without using too much memory |
| Queue full | Trace/Debug dropped from 80% of the capacity, Information at 100%; Warning and above never | Errors are never the first to go |
| Target buffer | 100 batches, then the fallback file | A slow target does not hold back the others |
| Retry | 3 retries, exponential backoff from 500 ms, with jitter | Handles transient outages |
| Circuit breaker | Opens after 5 failed batches, for 30 s; then one attempt decides | Don't hammer a service that is already down |
| Fallback | JSON Lines files in `./logs/fallback`, one per target and day | No logs lost when the cloud doesn't answer |
| Shutdown | Flush for up to 5 s | Last messages are saved on exit |
| Files | A file a day (local date), a new one at 10 MB, 7 days kept | Bounded disk use with no maintenance |

Relative paths are resolved against `AppContext.BaseDirectory`, not the current directory: for services and scheduled tasks the current directory is often a system folder.

## Reliability

- **The calling thread stays free.** The only synchronous work is building the `LogEntry` and writing it to the queue. `IsEnabled` is handled by MEL, so disabled levels cost nothing.
- **Targets are isolated.** Each has its own buffer, retry policy and circuit breaker: if one goes down, the others keep writing. A full buffer sends batches to the fallback file, never back to the queue.
- **Batches are retried whole.** A target writes a batch all or nothing; a retry never duplicates an entry.
- **Nothing lost silently.** Undeliverable batches go to the fallback file; dropped entries are counted in the self-log.
- **Self-logging.** Ostrakon's own errors go to `System.Diagnostics.Debug` and to `ostrakon-selflog-{yyyyMMdd}.txt` in the fallback folder, never through the logging pipeline, so they cannot cause a logging loop and a broken target cannot hide its own errors.
- **No logging loops.** Entries logged on the pipeline's own threads, for example by a target's `HttpClient`, are not sent back to the targets.
- **Clean shutdown.** With the generic host, a hosted service flushes pending entries when the host stops, within `ShutdownTimeout`; without a host, disposing the logger factory does the same. Out of time, the retries stop and the rest goes to the fallback file.
- **Files shared while written.** Log files are opened for reading and deleting by others; a file emptied or deleted from outside is reopened before the next batch.
- **Works with `[LoggerMessage]`**, Native AOT and trimming: no reflection in the core, JSON written with `Utf8JsonWriter`, the packages marked `IsAotCompatible`.

## Extension points

In order of importance; the first covers almost every case. The tutorial writes one of each in [chapters 8](tutorial/08-a-target-of-your-own.md) and [9](tutorial/09-enrichers-and-formatters.md); the reference is [Extending Ostrakon](extending.md).

| Extension point | Contract | Runs |
|---|---|---|
| **Target** | `IOstrakonTarget.WriteAsync(batch, ct)`; optionally `OstrakonTarget` with `InitializeAsync`, `FlushAsync`, `DisposeAsync` | In the background, one call at a time per target |
| **Enricher** | `IOstrakonEnricher.Enrich(LogEntryBuilder)` | On the calling thread, for every entry |
| **Formatter** | `IOstrakonFormatter.Format(entry, writer)` | In the background, for text targets |
| **Wrapper** | `OstrakonBuilder.WrapTargets((target, services) => ...)` | When each target is created; the wrapper writes in its place |

A third-party target package follows the conventions of the official ones: its own namespace (`Mafesoft.Logging.Ostrakon.*` is reserved), a `To<Name>(...)` extension with the one essential parameter and a `minLevel`, and optionally a configuration key.

## Targets

| Package | Method | Config key | Since |
|---|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | `File`, `Console` | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)`, `ToOpenTelemetry()` | `OpenTelemetry` | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | `Http` | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | | 1.1.0 |

The core package depends only on `Microsoft.Extensions.*`; each remote target is a package of its own, so an application downloads only what it uses. The defaults, dependencies and settings of each are in [Targets](targets.md).

### OpenTelemetry

Logs are exported over OTLP, gRPC or HTTP/protobuf, with OpenTelemetry's own exporter, **one export per batch**: the exporter's processor never exports on its own schedule. Endpoint, protocol, headers and service name fall back to the standard `OTEL_*` variables, which is what makes a .NET Aspire project work with no settings. A failed export throws, so the batch gets the retries, circuit and fallback of every target.

### HTTP

Each batch is **one `POST`** to an endpoint of the application's own: a JSON array whose elements are the JSON objects of the files, written by the same formatter, so a server reads what it would read in a file. The body is compressed with gzip, since log lines repeat themselves, and the headers of the options carry an API key or a token. The package depends only on `HttpClient`: the platform's handler on Android and iOS, a pooled `SocketsHttpHandler` that renews its connections elsewhere. An answer other than 2xx throws, with the same retries, circuit and fallback as every target. Its configuration key is the first that takes an object besides a value, registered with `OstrakonConfiguration.RegisterSection`.

### Client applications

MAUI apps log through the same MEL, but on scattered devices that are often offline and can be killed at any time. `UseMauiDefaults()` adapts the pipeline instead of adding a second one: the fallback folder moves to the app data folder; the remote targets are wrapped, through `WrapTargets`, in an **offline buffer** that sends a batch straight away when nothing is waiting and otherwise keeps it in a capped file on disk, sent oldest first when the endpoint answers again, also at the next launch (a failed send is not an error there: the buffer is the fallback, so no retries are spent offline); the provider is flushed when a window is stopped or destroyed; an enricher adds the device and an anonymous session id. The package uses only the cross-platform API of MAUI and targets `net10.0`, so it builds without the MAUI workload. A client never connects to a database: it sends to an endpoint of its own (`ToHttp`) or to a collector (`ToOpenTelemetry`). See [.NET MAUI](maui.md).

## Solution structure

| Folder | Content |
|---|---|
| `src` | `Ostrakon`, the core with the file and console targets; one project per target package (placeholders until they are released) |
| `tests` | `Ostrakon.Tests`, the unit tests of the pipeline and the targets; `Ostrakon.Tutorial.Tests`, the output of every lesson checked against its chapter; `Ostrakon.IntegrationTests`, an empty project with no tests yet, only built by CI |
| `samples` | `Ostrakon.Tutorial`, the lessons of the [tutorial](tutorial/README.md); `MinimalApi`, `CustomTarget`, `MauiSample` |
| `docs` | This document, the [tutorial](tutorial/README.md) and the reference pages |

Projects use short names; `src/Directory.Build.props` maps them to `Mafesoft.Logging.{Project}` for the assembly, the root namespace and the package id. Every package of the repository has the same version, set once in `Directory.Build.props`, always `major.minor.patch` ([semantic versioning](https://semver.org)).

### Release

A tag `vX.Y.Z` that matches `<Version>` starts the [NuGet workflow](../.github/workflows/nuget.yml): it runs the tests, packs every package under `src/` (placeholders are skipped), publishes them on nuget.org with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), and creates the GitHub release with the notes of the [changelog](../CHANGELOG.md).
