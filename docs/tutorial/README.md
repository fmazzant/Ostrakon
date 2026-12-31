# Ostrakon tutorial

A hands-on path through Ostrakon, one idea at a time. Each chapter explains one idea and comes with a lesson you can run.

| Chapter | You learn | Lesson |
|---|---|---|
| [1. A first log](01-a-first-log.md) | Ostrakon as a provider of `Microsoft.Extensions.Logging`: `AddOstrakon()` in one line, the JSON Lines files in `./logs` next to the application, a call that only queues its entry, the message, the template and the typed properties of a line | `1` |
| [2. Levels and filters](02-levels-and-filters.md) | The levels from the standard `Logging:LogLevel`, applied by MEL before any provider; `Logging:Ostrakon:LogLevel` for Ostrakon only; the `minLevel` of one target; what another provider receives from the same section | `2` |
| [3. What an entry carries](03-what-an-entry-carries.md) | The `LogEntry` every target receives: message and template, the arguments as typed properties, scopes as properties or as text, the closest to the call wins, the whole exception as text, event ids and `[LoggerMessage]` | `3` |
| [4. The log files](04-the-log-files.md) | The file target and its defaults: a file a day in local time, a new numbered file at the size limit, only its own expired files deleted, `PlainText` and `JsonIndented` for people, `SplitByLevel` for `-error`, `-warning` and `-info`, files read and emptied while they are written | `4` |
| [5. From appsettings.json](05-from-appsettings.md) | `AddOstrakon()` and `Logging:Ostrakon`: one key one target, its value the one required parameter, the object form of `File` and `Console`, `false`, official packages loaded by their key, configuration and code together, mistakes ignored and reported in the self-log, targets that follow the file while the application runs | `5` |
| [6. Batches, flush and shutdown](06-batches-flush-and-shutdown.md) | The pipeline: the logger, the queue, the dispatcher, a runner per target; batches by size or by time, a full queue that drops the low levels first and never warnings or errors, `FlushAsync`, the flush at shutdown within `ShutdownTimeout` | `6` |
| [7. When a target fails](07-when-a-target-fails.md) | Retries with exponential backoff, the fallback file `{Target}-{yyyyMMdd}.jsonl`, the circuit breaker open, half-open and closed again, the self-log, and the other targets that never notice | `7` |
| [8. A target of your own](08-a-target-of-your-own.md) | `IOstrakonTarget`, one method; what a target does and what Ostrakon does for it; `OstrakonTarget` with `InitializeAsync`, `FlushAsync` and `DisposeAsync`; an instance, `To<T>()` from the container, a factory; an extension method and a configuration key with `RegisterKey` | `8` |
| [9. Enrichers and formatters](09-enrichers-and-formatters.md) | `IOstrakonEnricher` on the thread that logs, `Add` that never replaces, the built-in `MachineName`, `Application`, `Environment`; `IOstrakonFormatter` for the file and console targets, a CSV file of your own | `9` |
| [10. Traces and spans](10-traces-and-spans.md) | `TraceId` and `SpanId` from `Activity.Current` on every entry: the lines of one request found together, a child span, no ids outside a request, W3C and hierarchical ids | `10` |
| [11. OpenTelemetry and .NET Aspire](11-opentelemetry-and-aspire.md) | `ToOpenTelemetry(endpoint)`: OTLP over gRPC or HTTP/protobuf, one request per batch, properties as attributes, the trace context; `ToOpenTelemetry()` from the `OTEL_*` variables of an Aspire AppHost; a collector that refuses, and the fallback file | `11` |
| [12. Shipping logs to a server](12-shipping-logs-to-a-server.md) | `ToHttp(url)`: one `POST` per batch, a JSON array compressed with gzip, an API key in `Headers`; the collection endpoint as a Minimal API with request decompression; an endpoint that refuses, and the fallback file | `12` |

## Running the lessons

You need the .NET 10 SDK. From the repository root:

```bash
dotnet run --project samples/Ostrakon.Tutorial                 # in Debug, the default: run them all
dotnet run --project samples/Ostrakon.Tutorial -c Release      # in Release, with no argument: list the lessons
dotnet run --project samples/Ostrakon.Tutorial -- 1            # run lesson 1
dotnet run --project samples/Ostrakon.Tutorial -- all          # run them all
```

The code of each lesson is in [`samples/Ostrakon.Tutorial/Lessons`](../../samples/Ostrakon.Tutorial/Lessons). Read it next to its chapter: the numbered comments in the code match the numbered steps in the text. Each lesson writes in a temporary folder of its own, deleted at the end, and prints paths relative to it; it hides what changes from a run or a machine to another, such as times, ports and the name of the machine.

## The output is tested

Every chapter shows the exact output of its lesson, in the first `text` block after its heading "Run it". The tests in [`tests/Ostrakon.Tutorial.Tests`](../../tests/Ostrakon.Tutorial.Tests) run each lesson and read that block from the chapter itself: if the output differs, the test fails. So the tutorial always matches the code, and a change that would make it wrong cannot go unnoticed.

Status: in version 1.1.0, the core package, the OpenTelemetry target and the HTTP target are covered by chapters 1 to 12; the MAUI package is described in [.NET MAUI](../maui.md). The tutorial grows with the code: every change that adds a feature adds or extends a chapter ([CONTRIBUTING.md](../../CONTRIBUTING.md)).
