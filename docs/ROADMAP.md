# Work plan

The [design document](DESIGN.md#versions) describes the versions of Ostrakon. This page breaks the work into small activities. Each activity is one complete step: code, xUnit tests, tutorial and documents together, and it ends with one commit. Activities are numbered version by version: **1.1.3** is the third activity of version 1.1.0. Within a version the numbers follow the order of the work, as planned when the activity was written down; the later versions are only sketched, so their activities will be split as they come closer.

Every activity follows the same rules:

- **Small and testable.** Every behavior has its unit tests in `tests/Ostrakon.Tests`; a remote target also has its integration tests against an emulator or a container.
- **Docs in the same step.** Every activity that adds a feature explains it in the [tutorial](tutorial/README.md): a new chapter, or a new section of an existing one, with a lesson whose output is tested, a "Try it yourself" and a "Remember". The design document, the reference pages and the [changelog](../CHANGELOG.md) change with the code too.
- **The defaults first.** A new target works with one required parameter; every other setting has a default that suits most applications, written in the design document with its reason.
- **One required parameter, one key.** Every target has a `To<Name>(...)` method and a key of `Logging:Ostrakon`, registered by its package.
- **Tick it here.** When an activity is done, its status below changes in the same commit.

Status: ✅ done · ⬜ to do

## Summary

| # | Area | Activity | Status |
|---|---|---|---|
| **1.0.0** | | **Core and OpenTelemetry** | ✅ |
| 1.0.1 | Pipeline | Provider, logger, queue, dispatcher, a runner per target | ✅ |
| 1.0.2 | Pipeline | Retry, circuit breaker, fallback file, self-log | ✅ |
| 1.0.3 | Targets | `FileTarget` and `ConsoleTarget`, JSON Lines and plain text | ✅ |
| 1.0.4 | Configuration | Zero-config `AddOstrakon()` and `Logging:Ostrakon` | ✅ |
| 1.0.5 | Correlation | Enrichers, TraceId and SpanId | ✅ |
| 1.0.6 | Samples | `MinimalApi`, `CustomTarget`, `MauiSample` | ✅ |
| 1.0.7 | Files | Files emptied while the application runs | ✅ |
| 1.0.8 | Files | `SplitByLevel` | ✅ |
| 1.0.9 | Targets | The OpenTelemetry target, with .NET Aspire | ✅ |
| 1.0.10 | Release | NuGet with Trusted Publishing, CI, CodeQL, Dependabot, changelog | ✅ |
| 1.0.11 | Docs | Design document, work plan, tutorial with tested lessons | ✅ |
| 1.0.12 | Closing | Final review and the release of 1.0.0 | ⬜ |
| **1.1.0** | | **HTTP and MAUI** | ⬜ |
| 1.1.1 | Targets | The HTTP target: gzip-compressed JSON batches to an endpoint | ⬜ |
| 1.1.2 | Server | The ingestion endpoint: `MapOstrakonIngest` | ⬜ |
| 1.1.3 | MAUI | `UseMauiDefaults()`: writable folders and the flush in the lifecycle | ⬜ |
| 1.1.4 | MAUI | The offline buffer | ⬜ |
| 1.1.5 | MAUI | The device enricher | ⬜ |
| 1.1.6 | Closing | `MauiSample` shipping its logs to `MinimalApi`; tutorial; release | ⬜ |
| **1.2.0** | | **Azure** | ⬜ |
| 1.2.1 | Targets | Azure Table Storage | ⬜ |
| 1.2.2 | Targets | Cosmos DB | ⬜ |
| 1.2.3 | Closing | Integration tests on Azurite and the Cosmos emulator in CI; tutorial; release | ⬜ |
| **1.3.0** | | **Relational databases** | ⬜ |
| 1.3.1 | Targets | `RelationalTarget` and the dialects, in the core | ⬜ |
| 1.3.2 | Targets | SQL Server | ⬜ |
| 1.3.3 | Targets | PostgreSQL | ⬜ |
| 1.3.4 | Targets | MySQL | ⬜ |
| 1.3.5 | Targets | SQLite | ⬜ |
| 1.3.6 | Closing | Integration tests with Testcontainers in CI; tutorial; release | ⬜ |
| **Later** | | **Under consideration** | ⬜ |
| — | Targets | `ToBlob`, `ToElastic`, `ToSeq`, with the same rule of one required parameter | ⬜ |

## 1.0.0: core and OpenTelemetry

### 1.0.1 The pipeline ✅

`OstrakonLoggerProvider` (`ILoggerProvider`, `ISupportExternalScope`, alias `Ostrakon`), `OstrakonLogger`, which builds an immutable `LogEntry` on the calling thread, `OstrakonQueue`, `Dispatcher` (batches by size and by time), `TargetRunner` (a buffer per target). The pipeline starts with the first entry. `FlushAsync`, the hosted service that flushes at shutdown, `ShutdownTimeout`. Tutorial: [chapters 1](tutorial/01-a-first-log.md), [3](tutorial/03-what-an-entry-carries.md) and [6](tutorial/06-batches-flush-and-shutdown.md).

### 1.0.2 When a target fails ✅

Retries with exponential backoff and jitter, the circuit breaker with its half-open attempt, the fallback file per target and day, the self-log in the fallback folder and in `Debug`, the queue that drops the low levels first. No logging loops: entries logged on the pipeline's threads are ignored. Tutorial: [chapter 7](tutorial/07-when-a-target-fails.md).

### 1.0.3 The file and console targets ✅

`FileTarget`: a file a day in local time, a new numbered file at the size limit, the expired files of the target deleted, files shared for reading; `ConsoleTarget`; the JSON Lines and plain text formatters, written without reflection. Tutorial: [chapter 4](tutorial/04-the-log-files.md).

### 1.0.4 Configuration ✅

`AddOstrakon()` without arguments: the targets of `Logging:Ostrakon`, read through MEL's provider configuration; the key registry, `OstrakonConfiguration.RegisterKey`, for trimming and Native AOT; the object form of `File` and `Console`; `false`; the official packages loaded by their key; without the section, the files in `./logs`. Mistakes ignored and reported in the self-log, from the moment the provider is created. Tutorial: [chapters 2](tutorial/02-levels-and-filters.md) and [5](tutorial/05-from-appsettings.md).

### 1.0.5 Enrichers and correlation ✅

`IOstrakonEnricher` and `LogEntryBuilder` (`Add` never replaces); the built-in enrichers `MachineName`, `Application`, `Environment`; `TraceId` and `SpanId` from `Activity.Current`; `IOstrakonFormatter`. Tutorial: [chapters 9](tutorial/09-enrichers-and-formatters.md) and [10](tutorial/10-traces-and-spans.md).

### 1.0.6 The samples ✅

`samples/MinimalApi`, `AddOstrakon()` in one line; `samples/CustomTarget`, a webhook target with a local receiver; `samples/MauiSample`, a MAUI app for Android and iOS that logs to its data folder. Tutorial: [chapter 8](tutorial/08-a-target-of-your-own.md) points to `CustomTarget`.

### 1.0.7 Files emptied while the application runs ✅

A file emptied, shortened or deleted from outside is reopened before the next batch, instead of being filled with NUL bytes up to the old position.

### 1.0.8 A file per group of levels ✅

`SplitByLevel`: `-error`, `-warning` and `-info` files, each rolled and retained on its own; in code and in `Logging:Ostrakon:File`. Tutorial: [chapter 4](tutorial/04-the-log-files.md). Issue [#14](https://github.com/fmazzant/Ostrakon/issues/14).

### 1.0.9 The OpenTelemetry target ✅

`Mafesoft.Logging.Ostrakon.OpenTelemetry`: `ToOpenTelemetry(endpoint)` and the key `OpenTelemetry`, OTLP over gRPC or HTTP/protobuf, one export per batch, failed exports thrown to the runner; `ToOpenTelemetry()` and `"OpenTelemetry": true` from the `OTEL_*` variables, for .NET Aspire. Tutorial: [chapter 11](tutorial/11-opentelemetry-and-aspire.md). Issue [#1](https://github.com/fmazzant/Ostrakon/issues/1).

### 1.0.10 Release ✅

The NuGet workflow with Trusted Publishing and the GitHub release from the changelog; the CI on Linux and Windows with coverage; CodeQL; Dependabot.

### 1.0.11 The documents ✅

The [design document](DESIGN.md), this work plan, and the [tutorial](tutorial/README.md): eleven chapters, each with a lesson in `samples/Ostrakon.Tutorial` whose output is checked against the chapter by `tests/Ostrakon.Tutorial.Tests`. The README in the shape of the design document. Found while writing chapter 5: the mistakes of the configuration were reported in the self-log before its folder was known, so they reached only `Debug`; fixed, with a test.

### 1.0.12 Final review and release ⬜

- Every chapter of the tutorial run on Linux and Windows in CI.
- Every public type and member with its XML documentation; the README of the packages on nuget.org read as a page of its own.
- The changelog complete; the tag `v1.0.0`.

## 1.1.0: HTTP and MAUI

The scenario: a MAUI app on scattered devices ships its logs to its own server, which writes them where it wants. Done when `samples/MauiSample` sends its logs to `samples/MinimalApi`, offline included, and the server writes them with its own targets.

### 1.1.1 The HTTP target ⬜

`Mafesoft.Logging.Ostrakon.Http`: `ToHttp(url)` and the key `Http`. A `POST` per batch, JSON compressed with gzip, an optional authentication header; serialization with `System.Text.Json` source generators. A response that is not a success throws, so the runner retries. Tutorial: a new chapter, with a local receiver as in chapter 11.

### 1.1.2 The ingestion endpoint ⬜

On the server, one line: `app.MapOstrakonIngest("/ingest").RequireAuthorization()`. It reads the batches of the HTTP target and feeds them into the server's own pipeline, keeping their timestamps, levels and properties. Where it lives (the core, the HTTP package or a server package of its own) is decided in this activity, and written in the design document.

### 1.1.3 `UseMauiDefaults()` ⬜

`Mafesoft.Logging.Ostrakon.Maui`: the files and the fallback in `FileSystem.AppDataDirectory`, a flush when the app goes to the background or its window is destroyed. What `MauiSample` does by hand today, in one call.

### 1.1.4 The offline buffer ⬜

Batches written to disk before they are sent, and sent when the network is back; capped (5 MB by default), the lower levels dropped first beyond it.

### 1.1.5 The device enricher ⬜

`AppVersion`, `Platform`, `OsVersion`, `DeviceModel`, and an anonymous `SessionId`, new at every launch. No personal data by default.

### 1.1.6 Closing ⬜

`MauiSample` ships its logs to `MinimalApi` with `UseMauiDefaults().ToHttp(...)`; the rules for client apps of [.NET MAUI](maui.md) checked one by one; the tutorial chapter of the MAUI package; release.

## 1.2.0: Azure

### 1.2.1 Azure Table Storage ⬜

`Mafesoft.Logging.Ostrakon.AzureTable`: `ToAzureTable(conn)`, key `AzureTable`. Table `OstrakonLogs`, partition key `yyyyMMdd`, row key the inverted ticks, so the newest come first.

### 1.2.2 Cosmos DB ⬜

`Mafesoft.Logging.Ostrakon.Cosmos`: `ToCosmos(conn)`, key `Cosmos`. Database `ostrakon`, container `logs`, partition `/day`, a TTL of 30 days.

### 1.2.3 Closing ⬜

The integration tests on Azurite and the Cosmos emulator, run in CI; the tutorial chapter; release.

## 1.3.0: relational databases

### 1.3.1 `RelationalTarget` and the dialects ⬜

A base class in the core, on `System.Data.Common` only, with the columns of the [design document](DESIGN.md#relational-databases-planned-130): the table created if missing, a batch in one transaction. A dialect per database: the creation script and the fastest way to write a batch.

### 1.3.2 – 1.3.5 SQL Server, PostgreSQL, MySQL, SQLite ⬜

One package each, its driver and its dialect: `SqlBulkCopy` for SQL Server, binary `COPY` and `jsonb` for PostgreSQL, a multi-row `INSERT` and `JSON` for MySQL, WAL mode and one transaction per batch for SQLite, in `./logs/ostrakon.db` by default.

### 1.3.6 Closing ⬜

The integration tests with Testcontainers, run in CI; the tutorial chapter, the same queries on the four databases; release.
