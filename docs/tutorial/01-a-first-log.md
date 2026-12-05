# 1. A first log

[Tutorial](README.md) · Lesson code: [`Lesson01AFirstLog.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson01AFirstLog.cs) · Tools of the lessons: [`LessonTools.cs`](../../samples/Ostrakon.Tutorial/Lessons/LessonTools.cs)

.NET already has a logging system, `Microsoft.Extensions.Logging` (MEL): `ILogger<T>` in the code, **providers** that decide where the entries go, and the `Logging` section of `appsettings.json` for the levels. ASP.NET Core, the Generic Host, Entity Framework and `HttpClient` all log through it.

Ostrakon does not replace it. It is **one more provider**: the application keeps logging with `ILogger`, and Ostrakon writes what it receives to files, the console, OpenTelemetry and, with the next packages, databases and HTTP endpoints. Nothing in the application's code knows it is there.

## One line

In an application with a host (ASP.NET Core, a worker, MAUI):

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddOstrakon();
```

That is all. Without a `Logging:Ostrakon` section in the configuration, the logs go to **JSON Lines files in `./logs`**, next to the application: one file a day, a new one at 10 MB, deleted after 7 days. `./logs` is resolved against the folder of the application (`AppContext.BaseDirectory`), not the current folder: a Windows service, whose current folder is `C:\Windows\System32`, still writes next to its executable.

The same in code, with a folder and a name of your choice:

```csharp
builder.Logging.AddOstrakon(o => o.ToFile(f =>
{
    f.Path = "D:/logs";
    f.FileName = "shop";
}));
```

`o` is an `OstrakonBuilder`: every target has a `To...` method on it, and every setting has a default. [Chapter 5](05-from-appsettings.md) does the same from `appsettings.json`, without code.

## The lesson

The lessons do not start a whole host: they build the same `ILoggingBuilder` on a service collection (`LessonLogging`), which is what `builder.Logging` is in an application. Each lesson writes in a temporary folder of its own (`LessonFolder`), deleted at the end, and prints paths relative to it.

```csharp
await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = folder.Fallback)
    .ToFile(f =>
    {
        f.Path = folder.Path;
        f.FileName = "shop";
    }))))
{
    var logger = logging.CreateLogger("Shop.Orders");
    logger.LogInformation("Order {OrderId} created for {Customer}", 42, "Anna");
    logger.LogWarning("Stock of {Product} is low: {Left} left", "pens", 3);
    logger.LogDebug("Cart of order {OrderId} recalculated", 42);

    output.WriteLine($"Files right after logging: {folder.Files().Count}");
}
```

1. `AddOstrakon(o => ...)` adds the provider and chooses the targets. `Configure` changes a setting of the pipeline; here, the folder of the fallback files ([chapter 7](07-when-a-target-fails.md)), so the lesson leaves nothing behind.
2. The logger is a plain `ILogger`. The application never refers to Ostrakon.
3. Right after the calls, **no file exists yet**. `LogInformation` built an entry and put it in a queue, and returned: writing happens in the background, a batch at a time ([chapter 6](06-batches-flush-and-shutdown.md)).
4. Disposing the logging, as stopping the host does, writes what is pending and closes the files.
5. The lesson reads the file back. It hides the timestamp, and two properties whose values change from a machine to another, `MachineName` and `Application` ([chapter 9](09-enrichers-and-formatters.md)).

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 1
```

```text
Files right after logging: 0
Files after the dispose:
  shop-{today}.jsonl
Its lines:
  {"timestamp":"…","level":"Information","category":"Shop.Orders","message":"Order 42 created for Anna","template":"Order {OrderId} created for {Customer}","properties":{"OrderId":42,"Customer":"Anna"}}
  {"timestamp":"…","level":"Warning","category":"Shop.Orders","message":"Stock of pens is low: 3 left","template":"Stock of {Product} is low: {Left} left","properties":{"Product":"pens","Left":3}}
```

Line by line:

- **The file** is `shop-{today}.jsonl`, `{today}` being the date as `yyyyMMdd` in local time. Without `FileName` it would take the name of the application.
- **One JSON object per line**, JSON Lines: every tool that reads logs (Seq, Loki, Elastic, `jq`, a script of your own) reads it one line at a time, and a line cut by a crash damages only itself.
- **The message and its template.** `message` is the text as a person reads it; `template` is the text with its holes, the same for every order: count them, group by them, alert on them.
- **The properties.** Every hole of the template is a property with its own type: `OrderId` is the number `42`, not the text `"42"`. A query for `properties.OrderId = 42` finds the order without parsing any text.
- **The debug entry is missing.** Not because of Ostrakon: the minimum level of MEL is `Information` when nobody says otherwise. [Chapter 2](02-levels-and-filters.md) is about levels.

## Try it yourself

- Remove `f.FileName = "shop"`. Which name does the file take, and why is it the name of the tutorial's assembly?
- Remove the whole `ToFile(...)` and write `AddOstrakon(o => o.ToFile())`. Where is the file now? Look in `samples/Ostrakon.Tutorial/bin/Debug/net10.0/logs`.
- Print `folder.Files().Count` after a `await Task.Delay(3000)` inside the `using`, instead of right after the calls. Does the file exist? [Chapter 6](06-batches-flush-and-shutdown.md) explains the 2 seconds.
- Log the same message twice with different orders. Which part of the two lines is equal, and which is not?

## Remember

- Ostrakon is a provider of `Microsoft.Extensions.Logging`: the application logs with `ILogger`, as always.
- `AddOstrakon()` alone writes JSON Lines files in `./logs`, next to the application, one a day, kept 7 days.
- A log call only queues the entry: the files are written in the background, and at the latest when the application stops.
- Every entry keeps its message, its template and its arguments as typed properties.

Next: [2. Levels and filters](02-levels-and-filters.md)
