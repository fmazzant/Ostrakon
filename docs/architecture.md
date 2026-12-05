# Architecture

A log message goes through five stages. Only the first one runs on the calling thread; everything else is asynchronous.

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      in-memory queue,    batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

| Component | Responsibility |
|---|---|
| `OstrakonLoggerProvider` | Implements `ILoggerProvider` and `ISupportExternalScope`. The only contact point with `Microsoft.Extensions.Logging`. |
| `OstrakonLogger` | Turns a log call into an immutable `LogEntry`, applies the enrichers and enqueues it. The only part that runs on the calling thread. |
| `OstrakonQueue` | A `Channel<LogEntry>` with a capacity limit. When it fills up it drops low levels first, never Warning or above. |
| `Dispatcher` | Background loop that builds batches (100 entries or 2 seconds) and hands them to each target. |
| `TargetRunner` | Wraps each target with a buffer, exponential retry, a circuit breaker and a file fallback. |
| `IOstrakonTarget` | The write contract. The only thing a new target has to implement. |

Each target has its own buffer, retry policy and circuit breaker: if one goes down, the others keep writing. If a remote target stays unreachable, its batches are diverted to the fallback file.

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

The built-in enrichers add:

| Property | Value |
|---|---|
| `MachineName` | `Environment.MachineName` |
| `Application` | The host's application name, or the entry assembly's name without a host |
| `Environment` | `IHostEnvironment.EnvironmentName`, when there is a host |
| `TraceId`, `SpanId` | From `Activity.Current` (W3C ids, or the hierarchical ids otherwise) |

## Defaults

The defaults are the real interface of the library: they should suit most projects without being touched. All of them can be changed, see [pipeline options](configuration.md#pipeline-options).

| Setting | Default | Reason |
|---|---|---|
| Minimum level | Whatever `Logging:LogLevel` says | No duplicated configuration |
| Batch size | 100 entries or 2 seconds | Few round trips to remote services |
| Queue capacity | 10,000 entries | Absorbs spikes without using too much memory |
| Queue full | Trace/Debug dropped from 80% of the capacity, Information at 100%; Warning and above never | Errors are never the first to go |
| Target buffer | 100 batches, then the fallback file | A slow target does not hold back the others |
| Retry | 3 retries, exponential backoff from 500 ms | Handles transient outages |
| Circuit breaker | Opens after 5 failed batches, for 30 s | Don't hammer a service that is already down |
| Fallback | Files in `./logs/fallback` | No logs lost when the cloud doesn't answer |
| Shutdown | Flush for up to 5 s | Last messages are saved on exit |

## Reliability

- **The calling thread stays free.** The only synchronous work is building the `LogEntry` and writing it to the queue. `IsEnabled` is handled by MEL, so disabled levels cost nothing.
- **Works with `[LoggerMessage]`.** Source-generated log methods work unchanged.
- **Native AOT and trimming.** No reflection in the core; `appsettings.json` binding uses an explicit key registry (`OstrakonConfiguration.RegisterKey`).
- **Self-logging.** Ostrakon's own errors (a failing target, an unknown configuration key) go to `System.Diagnostics.Debug` and to a text file in the fallback folder, never through the logging pipeline, so they cannot cause a logging loop.
- **No logging loops.** Entries logged while a target is writing (for example by its `HttpClient`) are not sent back to that target.
- **Clean shutdown.** With the generic host, a hosted service flushes pending entries when the host stops, within `ShutdownTimeout`. Without a host, disposing the logger factory does the same.
