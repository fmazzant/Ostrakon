# 8. A target of your own

[Tutorial](README.md) · Lesson code: [`Lesson08ATargetOfYourOwn.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson08ATargetOfYourOwn.cs) · A whole example: [`samples/CustomTarget`](../../samples/CustomTarget)

The targets of Ostrakon cover the common destinations. Sooner or later an application needs one more: a pager, a chat webhook, the table of a legacy system. Writing it is the main extension point of Ostrakon, and it is **one method**.

## One method

```csharp
public interface IOstrakonTarget
{
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}
```

The target receives a batch and writes it. Everything of chapters 2, 6 and 7 is done around it by Ostrakon: the level filter of its registration, the batches, the buffer, the retries, the circuit breaker, the fallback file, the flush at shutdown. The target:

- **throws** to report a failure, and does not catch to retry by itself;
- writes the batch **all or nothing**, so a retry never writes an entry twice;
- is **never called concurrently**: the calls for one target come one at a time, so it needs no lock;
- does not filter levels with a `Where`: that is the `minLevel` of its registration.

A log written by the target itself while it writes, by its `HttpClient` for example, is not sent back to it: Ostrakon ignores the entries logged on the threads of its pipeline, so a target cannot feed itself in a loop.

## Setup, flush and cleanup

A target that needs to prepare something (a connection, a table), to flush its own buffer, or to release resources derives from the optional base class:

```csharp
public abstract class OstrakonTarget : IOstrakonTarget, IAsyncDisposable
{
    public virtual ValueTask InitializeAsync(CancellationToken ct) => default;   // once, in the background, before the first write
    public abstract ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
    public virtual ValueTask FlushAsync(CancellationToken ct) => default;        // at every flush, and at shutdown
    public virtual ValueTask DisposeAsync() => default;                          // once, after the last flush
}
```

`InitializeAsync` runs in the background as soon as the pipeline starts, so a wrong connection string shows up in the self-log at once, not at the first error. If it throws, it is called again before the next write.

## Three ways to register it

| Overload | When |
|---|---|
| `o.To(new MyTarget(...))` | A ready-made instance |
| `o.To<MyTarget>()` | Created by the dependency injection container, with its services injected |
| `o.To(sp => new MyTarget(...))` | A factory, for parameters and services together |

Each takes a `minLevel`. The container and the factory run **once, when the first entry is logged**: the services exist by then, even those that log themselves (`HttpClient`, Entity Framework). Keep them quick: I/O belongs in `InitializeAsync`.

## Making it look built-in

An extension method on `OstrakonBuilder`, with the one required parameter and a `minLevel`:

```csharp
public static OstrakonBuilder ToPager(this OstrakonBuilder builder, Pager pager, LogLevel minLevel = LogLevel.Error)
    => builder.To(new PagerTarget(pager), minLevel);
```

And a key for `appsettings.json` ([chapter 5](05-from-appsettings.md)), registered once, before the host is built:

```csharp
OstrakonConfiguration.RegisterKey("Pager", (builder, value) => builder.ToPager(pager, Enum.Parse<LogLevel>(value)));
```

```json
"Logging": { "Ostrakon": { "Pager": "Error" } }
```

The section is read when the provider is created, after the container is built: what a key does can add targets, not register services. A published package registers its key in a module initializer; the conventions are in [Extending Ostrakon](../extending.md).

## The lesson

Two targets. The `PagerTarget` derives from `OstrakonTarget` and prints every step of its life; it is turned on by its key, `"Pager": "Error"`. The `AuditTarget` only implements the interface, and receives an `AuditStore` from the container:

```csharp
l.AddConfiguration(configuration.GetSection("Logging"));
l.AddOstrakon();                                       // the pager, from its key
l.AddOstrakon(o => o.To<AuditTarget>(LogLevel.Warning));
```

The lesson logs an information entry, a warning and an error, flushes, logs a critical entry and disposes the logging. The lines that start with `(the lesson ...)` are printed by the lesson; the `pager:` lines by the target, from the background.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 8
```

```text
pager: connected
pager: page sent, [ERR] Shop.Payments: Payment for order 43 failed
pager: flushed, 1 pages since the last flush
(the lesson flushed)
(the lesson disposes the logging)
pager: page sent, [CRT] Shop.Payments: Payments stopped: 7 pending
pager: flushed, 1 pages since the last flush
pager: disconnected
The audit store holds: [WRN] Shop.Payments: Card of order 42 expires this month | [ERR] Shop.Payments: Payment for order 43 failed | [CRT] Shop.Payments: Payments stopped: 7 pending
```

- **`connected`** comes first, from `InitializeAsync`, before the first write.
- **The pager pages errors only**: the level of its key. The information entry and the warning never reach it.
- **`flushed`** follows the flush of the lesson, and again the shutdown, before **`disconnected`**: a target that buffers has its chance to write everything.
- **The audit store** holds the warning and above, written by a target the container created with its service.

## Try it yourself

- Write `"Pager": "Warning"` in the configuration. Which pages are sent?
- Make `InitializeAsync` throw the first time it is called. What does the self-log say, and is any page lost?
- Register the audit target with `o.To(sp => new AuditTarget(sp.GetRequiredService<AuditStore>()), LogLevel.Warning)`. Does anything change?
- Run `samples/CustomTarget`, a target that posts to a chat webhook, with a local receiver that fails its first request.

## Remember

- A target is one method, `WriteAsync(batch, ct)`: it writes, and throws to report a failure.
- Batches, filter, retries, circuit, fallback and shutdown are Ostrakon's, the same for every target.
- `OstrakonTarget` adds `InitializeAsync`, `FlushAsync` and `DisposeAsync` for targets that need them.
- Register it as an instance, from the container or with a factory; an extension method and a key make it look built-in.

Next: [9. Enrichers and formatters](09-enrichers-and-formatters.md)
