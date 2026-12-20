# 12. Shipping logs to a server

[Tutorial](README.md) · Lesson code: [`Lesson12ShippingLogsToAServer.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson12ShippingLogsToAServer.cs) · Package: `Mafesoft.Logging.Ostrakon.Http`

Sometimes the logs must reach a server of your own, not a collector: an application installed at a customer's site, a desktop or mobile app, a service with no OpenTelemetry backend at hand. The HTTP target sends them to an endpoint you write, with nothing but `HttpClient`, and the server decides where they go: its own files, a database, a queue.

```bash
dotnet add package Mafesoft.Logging.Ostrakon.Http
```

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToHttp("https://logs.example.com/ingest", h => h.Headers["X-Api-Key"] = apiKey));
```

```json
"Logging": {
  "Ostrakon": {
    "File": true,
    "Http": { "Url": "https://logs.example.com/ingest", "Headers": { "X-Api-Key": "..." } }
  }
}
```

`"Http": "https://logs.example.com/ingest"` is the short form, for an endpoint without headers.

## What is sent

- **One `POST` per batch.** Each batch of [chapter 6](06-batches-flush-and-shutdown.md) is one request: a hundred entries, one request.
- **A JSON array**, `Content-Type: application/json; charset=utf-8`. Each element is the JSON object of the files of [chapter 1](01-a-first-log.md): `timestamp`, `level`, `category`, `eventId`, `eventName`, `message`, `template`, `properties`, `exception`, `traceId`, `spanId`, each only when it has a value.
- **Compressed with gzip**, `Content-Encoding: gzip`: log lines repeat themselves and shrink to a fraction, which matters on a mobile connection.
- **The headers** of `Headers` on every request: an API key, `Authorization: Bearer ...`, a tenant.

| Option | Default | What it does |
|---|---|---|
| `Url` | required | The endpoint, `http` or `https` |
| `Headers` | none | Sent with every request |
| `Compress` | `true` | gzip the body; turn it off only for an endpoint that cannot decompress |
| `Timeout` | 10 seconds | How long one request may take |

## The endpoint on the server

The endpoint is yours: any server that accepts a `POST` with a JSON array will do. In ASP.NET Core it is a few lines; the request decompression middleware takes care of gzip:

```csharp
builder.Services.AddRequestDecompression();

app.UseRequestDecompression();
app.MapPost("/ingest", async (HttpRequest request, ILogger<Program> logger) =>
{
    if (request.Headers["X-Api-Key"] != apiKey)
    {
        return Results.Unauthorized();
    }

    using var body = await JsonDocument.ParseAsync(request.Body);
    foreach (var entry in body.RootElement.EnumerateArray())
    {
        // Write it where the server keeps its logs: a file, a database, a queue.
    }

    return Results.NoContent();
});
```

An endpoint on the internet must check who calls it, with an API key or a token, and limit the size of the requests: whoever has the key can write in your logs.

## An endpoint that refuses

An answer other than 2xx, a timeout or a network error **throws**: the batch gets the retries, the circuit breaker and the fallback file of [chapter 7](07-when-a-target-fails.md), as for any target. The fallback file is `HttpTarget-{yyyyMMdd}.jsonl`.

## The lesson

The lesson starts the endpoint above, a Minimal API on a free local port that keeps what it receives, with the API key `secret`. A small middleware before the decompression keeps the original `Content-Encoding`, only to print it.

1. `ToHttp(url, h => h.Headers["X-Api-Key"] = "secret")`: two entries, a flush.
2. The same with the key `wrong`: the endpoint answers 401; one retry, 10 ms apart.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 12
```

```text
A collection endpoint listens on http://127.0.0.1:<port>/ingest
ToHttp(url), with an API key:
  POST /ingest application/json; charset=utf-8, Content-Encoding gzip: 204 No Content
  {"timestamp":"…","level":"Information","category":"Shop.Orders","message":"Order 42 created for Anna","template":"Order {OrderId} created for {Customer}","properties":{"OrderId":42,"Customer":"Anna"}}
  {"timestamp":"…","level":"Warning","category":"Shop.Orders","message":"Stock of pens is low","template":"Stock of {Product} is low","properties":{"Product":"pens"}}
A wrong API key:
  2 requests: 401 Unauthorized, 401 Unauthorized
  fallback: Payment for order 44 failed
```

- **One request** for the two entries: a batch is one `POST`, its body compressed.
- **The entries** are the JSON objects of the files, in an array: the server reads them with any JSON parser.
- **The wrong key**: two requests, the attempt and its retry, then the entry in the fallback file, where nothing is lost.

## Try it yourself

- Set `h.Compress = false` and print the size of the body in the endpoint, with and without gzip, for a hundred entries.
- Log with `minLevel: LogLevel.Warning` on `ToHttp` and `ToFile()` without it: everything stays in the local files, only the warnings travel.
- Point `samples/MinimalApi` at the endpoint of another application with `"Http": "http://localhost:5000/ingest"`.

## Remember

- `ToHttp(url)` POSTs each batch as a JSON array compressed with gzip, with the headers of `Headers`.
- The entries are the JSON objects of the files; the endpoint is yours, a few lines of Minimal API.
- A refused request is retried, then saved in the fallback file, as for every target.

This is the last chapter of the tutorial.
