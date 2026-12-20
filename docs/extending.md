# Extending Ostrakon

Reference · [Design document](DESIGN.md#extension-points) · Tutorial: [a target of your own](tutorial/08-a-target-of-your-own.md), [enrichers and formatters](tutorial/09-enrichers-and-formatters.md)

Ostrakon has three extension points, in order of importance. The first covers almost every case.

## Targets: write to a new destination

```csharp
public interface IOstrakonTarget
{
    ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
}
```

One method that receives a batch. Batching, the level filter, retry, circuit breaking and fallback are handled by the `TargetRunner`: the target only writes, and throws to report a failure. Targets that need setup (for example, creating a table) can derive from the optional base class:

```csharp
public abstract class OstrakonTarget : IOstrakonTarget, IAsyncDisposable
{
    public virtual ValueTask InitializeAsync(CancellationToken ct) => default;   // once, in the background
    public abstract ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct);
    public virtual ValueTask FlushAsync(CancellationToken ct) => default;        // at shutdown
    public virtual ValueTask DisposeAsync() => default;
}
```

### Example: a webhook target

A target that posts errors to a chat webhook (Teams, Slack, ...). This is a shortened version of [`samples/CustomTarget`](../samples/CustomTarget), which runs offline with a local receiver.

```csharp
public sealed class WebhookTarget(Uri url, HttpClient? http = null) : IOstrakonTarget
{
    private static readonly HttpClient SharedClient = new();
    private readonly HttpClient _http = http ?? SharedClient;

    public async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        // One request per batch: on failure Ostrakon retries the whole batch, nothing is sent twice
        var text = string.Join('\n', batch.Select(e => $"[{e.Level}] {e.Category}: {e.Message}"));
        using var response = await _http.PostAsJsonAsync(url, new { text }, ct);
        response.EnsureSuccessStatusCode();   // throwing asks Ostrakon to retry
    }
}

// An extension method makes it look like a built-in target
public static class WebhookTargetExtensions
{
    public static OstrakonBuilder ToWebhook(this OstrakonBuilder b, string url, LogLevel minLevel = LogLevel.Error)
        => b.To(new WebhookTarget(new Uri(url)), minLevel);
}

builder.Logging.AddOstrakon(o => o.ToFile().ToWebhook("https://..."));
```

The level filter is the `minLevel` of the registration, not a `Where` inside the target.

### Registering a target

| Overload | When |
|---|---|
| `o.To(new MyTarget())` | A ready-made instance |
| `o.To<MyTarget>()` | Created by the DI container, with dependencies injected |
| `o.To(sp => new MyTarget(...))` | A factory, for parameters plus services |

Factories run once, when the first entry is logged, so they may resolve services that themselves log (such as `HttpClient`). Keep them quick: I/O belongs in `InitializeAsync`, which runs in the background.

### A configuration key

To turn the target on from `appsettings.json`, register a key once, before the host is built:

```csharp
OstrakonConfiguration.RegisterKey("Webhook", (b, value) => b.ToWebhook(value));
```

```json
"Logging": { "Ostrakon": { "File": true, "Webhook": "https://..." } }
```

The section is read when the logger provider is created, after the service container is built: what a key does can add targets but not register services.

The official packages register their key in a module initializer, and Ostrakon loads `Mafesoft.Logging.Ostrakon.{Key}` the first time it meets an unknown key, so their keys work without code. A third-party package registers its key itself, as above.

## Enrichers: add data to every entry

```csharp
public interface IOstrakonEnricher
{
    void Enrich(LogEntryBuilder entry);   // entry.Add("TenantId", ...)
}

o.Enrich<TenantEnricher>();               // created by DI, e.g. reads IHttpContextAccessor
o.Enrich(new StaticEnricher());           // or a ready-made instance
```

Enrichers run on the calling thread: keep them fast and allocation-free where possible.

## Formatters: change the text format

Used only by text targets (file, console). JSON Lines and a readable single-line format are included.

```csharp
public interface IOstrakonFormatter
{
    void Format(LogEntry entry, TextWriter writer);
}

o.ToFile(f => f.Formatter = OstrakonFormatters.PlainText);
```

## Wrappers: change how every target writes

`WrapTargets` receives each target when it is created, those of the code and those of `Logging:Ostrakon`, and returns the target Ostrakon uses: a new one that writes to it, or the same one. `UseMauiDefaults()` of the MAUI package uses it to put an offline buffer in front of the remote targets.

```csharp
o.WrapTargets((target, services) => target is FileTarget ? target : new SamplingTarget(target));
```

The wrapper is the target Ostrakon sees: its type name is the one of the fallback file and of the self-log, it gets the retries and the circuit breaker, and it must initialize, flush and dispose the target it wraps. Wrappers run in the order they were added.

## Publishing a target package

Conventions for a third-party target, so it feels like an official one:

- A package under your own namespace, e.g. `Contoso.Logging.Ostrakon.Webhook` (`Mafesoft.Logging.Ostrakon.*` is reserved for the official packages).
- A `To<Name>(...)` extension method on `OstrakonBuilder` whose only required parameter is the essential one (URL, connection string), with a `minLevel` parameter.
- Optionally, a key for `appsettings.json` registered with `OstrakonConfiguration.RegisterKey`.
