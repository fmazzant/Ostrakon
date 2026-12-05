# CustomTarget sample

How to write your own Ostrakon target: a `WebhookTarget` that posts errors to a chat webhook (Teams, Slack, Discord, ...), made to look like a built-in target.

| File | What it shows |
|---|---|
| `WebhookTarget.cs` | The target: one `WriteAsync` method that receives a batch |
| `WebhookTargetExtensions.cs` | `ToWebhook(url)` on `OstrakonBuilder`, and the `Webhook` key for `appsettings.json` |
| `DemoWebhookReceiver.cs` | A local stand-in for Teams or Slack, so the sample runs offline |
| `Program.cs` | A console app on the .NET Generic Host |

## The target only writes

```csharp
public sealed class WebhookTarget(Uri url, HttpClient? http = null) : IOstrakonTarget
{
    public async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        // build one message for the whole batch ...
        using var response = await _http.PostAsJsonAsync(url, message, WebhookJsonContext.Default.WebhookMessage, ct);
        response.EnsureSuccessStatusCode();
    }
}
```

Everything else is done by Ostrakon:

- **Level filter:** `ToWebhook` registers the target with `minLevel: LogLevel.Error`, so the target never sees Information or Warning entries.
- **Batching:** entries arrive in batches of up to 100, or every 2 seconds. The target sends one request per batch, so a retry never posts the same entry twice.
- **Retries, circuit breaker, fallback:** to report a failure the target throws. Ostrakon retries with backoff, stops calling a target that keeps failing, and saves the entries it could not deliver to `logs/fallback`.
- **No logging loops:** the `HttpClient` may log while the target writes; those entries are ignored instead of coming back to the target.

## Two ways to turn it on

In code:

```csharp
builder.Logging.AddOstrakon(o => o.ToFile().ToWebhook("https://example.webhook.office.com/..."));
```

Or from `appsettings.json`, after registering the key once at startup:

```csharp
WebhookTargetExtensions.RegisterWebhookKey();   // OstrakonConfiguration.RegisterKey("Webhook", ...)
builder.Logging.AddOstrakon();
```

```json
"Logging": {
  "Ostrakon": {
    "File": true,
    "Webhook": "http://localhost:5080/hook"
  }
}
```

The section is read when the logger provider is created, after the service container is built. What a key does can therefore add targets but not register services. That is why the target keeps its own `HttpClient` rather than taking one from DI.

## Run it

```bash
dotnet run --project samples/CustomTarget
```

The webhook in `appsettings.json` points to `localhost`, so the sample starts a local receiver that prints what it gets. The receiver answers the first request with 503 to show the retry:

```text
webhook  503 Service Unavailable (simulated outage, Ostrakon will retry)
webhook  200 OK, message received:
         [Error] CustomTarget.Orders: Payment for order 1002 failed -> System.TimeoutException: The payment gateway did not answer within 30 seconds.
         [Critical] CustomTarget.Orders: Order queue stopped: 17 orders pending
```

All four entries, Information and Warning included, are also written to `logs/CustomTarget-{yyyyMMdd}.jsonl` in the application folder.

To post to a real channel, put a Teams or Slack incoming webhook URL in `Logging:Ostrakon:Webhook`.

Targets, enrichers, formatters and the conventions for publishing a target package are described in [Extending Ostrakon](../../docs/extending.md).
