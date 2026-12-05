# 6. Batches, flush and shutdown

[Tutorial](README.md) · Lesson code: [`Lesson06BatchesAndFlush.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson06BatchesAndFlush.cs)

In [chapter 1](01-a-first-log.md) the file did not exist right after the log calls. This chapter is about what happens in between, the **pipeline**, and about the two moments an application can wait for it: a flush, and the shutdown.

## The way of an entry

```
ILogger<T>  ──►  OstrakonLogger  ──►  OstrakonQueue  ──►  Dispatcher  ──►  TargetRunner ×N  ──►  targets
(app code)       builds LogEntry      in-memory queue,    batches of        own buffer, retry,
                 + enrichers          10,000 entries      100 entries / 2s  circuit breaker, fallback
```

1. **On the thread that logs**, and only there: the `LogEntry` is built ([chapter 3](03-what-an-entry-carries.md)), the enrichers run ([chapter 9](09-enrichers-and-formatters.md)), and the entry goes in the queue. No I/O, no lock held while writing: the call returns.
2. **The dispatcher**, a background loop, reads the queue and forms **batches**: a batch leaves when it has `BatchSize` entries (100), or when its first entry has waited `BatchInterval` (2 seconds), whichever comes first. Under load the batches are full and leave at once; in a quiet moment an entry waits at most 2 seconds.
3. **Each target** has a runner with a buffer of its own: the dispatcher hands every batch to every runner and goes back to the queue. A slow target makes only its own buffer grow ([chapter 7](07-when-a-target-fails.md)).

Batches are what make remote targets affordable: one request for a hundred entries instead of a hundred requests. A file target gains too: one write and one flush per batch.

## When the queue is full

The queue holds `QueueCapacity` entries (10,000). An application that logs faster than its targets write, for long enough, fills it, and something has to give. Ostrakon drops **the least useful entries first**: `Trace` and `Debug` from 80% of the capacity, `Information` at 100%. `Warning`, `Error` and `Critical` are **never** dropped: when things go wrong, the errors are what is needed, and they are not the first to go. How many were dropped is written in the self-log.

## Flush

`OstrakonLoggerProvider.FlushAsync` sends what is waiting without waiting for the interval, and completes when every target has written it and flushed. An application rarely needs it; a mobile app does, when it goes to the background and may be killed without warning ([.NET MAUI](../maui.md)):

```csharp
var provider = services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>().Single();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
await provider.FlushAsync(timeout.Token);
```

The token bounds the wait: if it expires, what is still pending is written in the background as usual.

## Shutdown

With a host, stopping it (`Ctrl+C`, a stop of the service, `await app.StopAsync()`) flushes Ostrakon before the process exits, through a hosted service. Without a host, disposing the service provider or the `LoggerFactory` does the same. Either way the wait is bounded by `ShutdownTimeout` (5 seconds): a target that does not answer cannot keep the application from stopping. When the time is up, the retries stop and what is left goes to the fallback file.

## The lesson

Small numbers, to see the batches: at most 3 entries each, sent 300 ms after their first entry at the latest. A `ListTarget` keeps the batches it receives, and the lesson prints the sizes of the new ones after each step.

```csharp
.Configure(x =>
{
    x.BatchSize = 3;
    x.BatchInterval = TimeSpan.FromMilliseconds(300);
})
```

1. Seven entries, then `FlushAsync`.
2. One entry, and no flush: the lesson looks at once, then 0.8 s later.
3. Two entries, then the dispose of the logging, as at the end of an application.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 6
```

```text
7 entries, then FlushAsync: batches of 3, 3, 1
1 entry, at once: none
1 entry, 0.8 s later: a batch of 1
2 entries, then the dispose: a batch of 2
Every entry, in order: 1 2 3 4 5 6 7 8 9 10
```

- **3, 3, 1**: two full batches left as soon as they were full; the seventh entry would have waited 300 ms, the flush sent it at once.
- **none, then 1**: an entry alone waits for the interval, then leaves by itself.
- **2 at the dispose**: nothing is lost when the application stops.
- **In order**: a target receives the entries in the order they were queued, batch after batch.

## Try it yourself

- Set `BatchSize = 100` and run again. What are the batches of the first step now?
- Remove the `await logging.FlushAsync()`. What does the first line print, and what would it print after a delay of 0.5 s?
- Set `BatchInterval = TimeSpan.FromSeconds(30)` and remove the flush and the delay. Is any entry lost at the dispose?
- Write a target whose `WriteAsync` waits 10 seconds, set `ShutdownTimeout = TimeSpan.FromSeconds(1)`, and look at the fallback folder after the dispose.

## Remember

- Only building the entry runs on the thread that logs; the rest is in the background.
- A batch leaves at `BatchSize` entries or `BatchInterval` after its first entry: 100 entries, 2 seconds.
- A full queue drops `Trace` and `Debug` first, then `Information`; never warnings and errors.
- `FlushAsync` writes what is pending now; stopping the host or disposing the provider writes it within `ShutdownTimeout`.

Next: [7. When a target fails](07-when-a-target-fails.md)
