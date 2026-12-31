# 5. From appsettings.json

[Tutorial](README.md) · Lesson code: [`Lesson05FromAppSettings.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson05FromAppSettings.cs)

Where the logs go changes from one environment to another: files on a developer's PC, OpenTelemetry in production, an endpoint on a customer's server. That decision belongs in the configuration, not in the code. With `AddOstrakon()` without arguments, Ostrakon reads its targets from **`Logging:Ostrakon`**, the same place where the built-in providers keep their settings (`Logging:Console`, `Logging:EventLog`).

```csharp
builder.Logging.AddOstrakon();
```

## One key, one target

Each key of the section turns on a target, and its value is that target's **only required parameter**:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
    "Ostrakon": {
      "File": true,
      "Console": true,
      "OpenTelemetry": "http://collector:4317"
    }
  }
}
```

| Key | Value | Same as |
|---|---|---|
| `File` | `true`, a folder, or an object with the settings of [chapter 4](04-the-log-files.md) | `ToFile()`, `ToFile(f => f.Path = value)`, `ToFile(f => ...)` |
| `Console` | `true`, or an object with `Formatter` | `ToConsole()`, `ToConsole(c => ...)` |
| `OpenTelemetry` | an endpoint, or `true` for the `OTEL_*` variables | `ToOpenTelemetry(value)`, `ToOpenTelemetry()` ([chapter 11](11-opentelemetry-and-aspire.md)) |
| `Http` | a URL, or an object with `Url` and `Headers` | `ToHttp(value)`, `ToHttp(url, h => ...)` ([chapter 12](12-shipping-logs-to-a-server.md)) |
| `LogLevel` | level filters for Ostrakon only ([chapter 2](02-levels-and-filters.md)) | |

A key set to `false` is skipped: switching a target off in `appsettings.Development.json` is one word. Without the section, or with a section that has only `LogLevel`, Ostrakon writes the files of [chapter 1](01-a-first-log.md).

The object form of `File` and `Console` takes the names of the settings in code; `Formatter` is `JsonLines` or `PlainText`. A formatter of your own can only be set in code.

## The package is loaded by its key

`"OpenTelemetry"` works without a line of code that mentions the package: the first time Ostrakon meets a key it does not know, it looks for the assembly `Mafesoft.Logging.Ostrakon.{Key}` among those of the application, loads it, and the package registers its key. Every official target package works this way. With Native AOT or trimming an assembly cannot be loaded by name: there, call its `To...` method in code. A target of your own registers its key with `OstrakonConfiguration.RegisterKey` ([chapter 8](08-a-target-of-your-own.md)).

## Code and configuration together

`AddOstrakon` can be called more than once: every call adds to the same setup. A common split is the targets in the configuration and what the configuration cannot express in code:

```csharp
builder.Logging.AddOstrakon();                                         // the targets of Logging:Ostrakon
builder.Logging.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = "/var/log/shop/fallback")         // pipeline settings
    .Enrich<TenantEnricher>());                                        // an enricher with its services
```

## A mistake does not stop the application

A configuration is often edited by hand on a server, by whoever installs the application. A wrong value must not keep it from starting, and must not go unnoticed. So a key nobody knows, a key without a value, a setting with a wrong name or a value that does not parse are **ignored, and reported in the self-log**: the file `ostrakon-selflog-{yyyyMMdd}.txt` in the fallback folder (`logs/fallback` by default), and the debug output. The target keeps the default of that setting and starts anyway. The self-log never goes through the logging pipeline itself, so a broken target cannot hide its own errors there.

## Changes while the application runs

The .NET hosts read `appsettings.json` with `reloadOnChange`: when the file changes, the configuration is read again. Ostrakon follows the section: a key added turns its target on, a key removed or set to `false` turns it off, a changed setting replaces the target with one that has the new settings, and a key that did not change keeps its target. The level filters already follow, through Microsoft.Extensions.Logging. Turning on the console for a while on a server, or `SplitByLevel` to look at the errors only, needs no restart.

A target turned off or replaced first writes the entries it already received, flushes and is closed; the entries logged after the change go to the new one. The targets added in code and the pipeline options never change.

## The lesson

A real host this time, `Host.CreateApplicationBuilder`, which reads `appsettings.json` from its content root. The lesson writes the file in its folder, with two mistakes in it:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
    "Ostrakon": {
      "File": {
        "Path": "<the folder of the lesson>/logs",
        "FileName": "shop",
        "Formatter": "PlainText",
        "RetainDays": "thirty"
      },
      "Seq": "http://seq:5341"
    }
  }
}
```

```csharp
builder.Logging.ClearProviders();
builder.Logging.AddOstrakon();
builder.Logging.AddOstrakon(o => o.Configure(x => x.FallbackPath = folder.Fallback));
```

`ClearProviders` removes the console and debug providers a host adds by default, so only Ostrakon writes. The lesson logs one entry of the application and two of Entity Framework, disposes the host, and prints the file and the self-log, without their times.

Then the change at runtime, with a file of its own, `reload.json`, the file target in `reload/` named `orders`: one entry, the file rewritten with `"SplitByLevel": true`, `Reload()` (what `reloadOnChange` does when the file changes, without waiting for the file watcher), two entries more.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 5
```

```text
logs/:
  shop-{today}.log
    <time> [INF] Shop.Orders: Order 42 created
    <time> [WRN] Microsoft.EntityFrameworkCore.Database: A query is slow (2100ms)
The self-log:
  Configuration key 'Logging:Ostrakon:File:RetainDays' has an unknown name or an invalid value 'thirty' and was ignored; the default is kept.
  Configuration key 'Logging:Ostrakon:Seq' is unknown and was ignored. Is the target's package installed and registered?
reload/, SplitByLevel turned on while the application runs:
  orders-{today}-error.log
    <time> [ERR] Shop.Orders: Payment for order 44 failed
  orders-{today}-info.log
    <time> [INF] Shop.Orders: Order 44 created
  orders-{today}.log
    <time> [INF] Shop.Orders: Order 43 created
```

- **The file** follows the object form: plain text, named `shop`, in the folder given, `.log` because the format is not JSON.
- **`Executed DbCommand`** is missing: `"Microsoft": "Warning"` keeps the information entries of every `Microsoft.*` category out, the slow query is a warning and passes.
- **`RetainDays: "thirty"`** is not a number: the target keeps 7 days, and says so.
- **`Seq`** is not a key Ostrakon knows, and no `Mafesoft.Logging.Ostrakon.Seq` assembly is there to register it: ignored, and said.
- **The reload**: order 43, logged before, is in the file of the first target; after `Reload()` the file target was replaced by one that splits by level, and order 44 went to `-info` and `-error`. The application never stopped.

## Try it yourself

- Write `"File": false`. What does Ostrakon write now, and why not the default files of chapter 1?
- Remove the whole `Ostrakon` section. Where do the logs go?
- Add `"Console": { "Formatter": "JsonLines" }` and run the lesson: the console target writes to the standard output, so its lines appear among those of the lesson.
- Add an `appsettings.Production.json` next to the other one with `"File": { "Formatter": "JsonLines" }`. Which settings of `File` are kept, and which change?

- In the lesson, rewrite `reload.json` with `"File": false` instead. Where does order 44 go now?

## Remember

- `AddOstrakon()` reads `Logging:Ostrakon`: each key turns on a target, its value is the one required parameter.
- `File` and `Console` also take an object with their settings; `false` switches a target off.
- Official target packages are loaded by their key; with Native AOT, call their `To...` method in code.
- `AddOstrakon` called twice adds to the same setup: configuration and code together.
- A wrong key or value is ignored and reported in the self-log, `ostrakon-selflog-{yyyyMMdd}.txt` in the fallback folder.
- The section is followed while the application runs: with `reloadOnChange`, targets turn on, off or change without a restart, and nothing already queued is lost.

Next: [6. Batches, flush and shutdown](06-batches-flush-and-shutdown.md)
