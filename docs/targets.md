# Targets

Reference · [Design document](DESIGN.md#targets) · Tutorial: [the log files](tutorial/04-the-log-files.md), [OpenTelemetry and .NET Aspire](tutorial/11-opentelemetry-and-aspire.md), [shipping logs to a server](tutorial/12-shipping-logs-to-a-server.md)

The core package has no dependencies beyond `Microsoft.Extensions.*`. Each remote target is a separate package, so you only download what you use. Every target has one required parameter; everything else has a default.

| Package | Method | Config key | Defaults | Dependency | Version |
|---|---|---|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | `File`, `Console` | `./logs/{app}-{yyyyMMdd}.jsonl`, rolled daily or at 10 MB, kept 7 days | none | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)`, `ToOpenTelemetry()` | `OpenTelemetry` | OTLP export (gRPC or HTTP/protobuf) with TraceId/SpanId correlation; `OTEL_EXPORTER_OTLP_*` variables, so .NET Aspire works out of the box | OpenTelemetry.Exporter.OpenTelemetryProtocol | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | `Http` | One `POST` per batch, a gzip-compressed JSON array of entries; optional headers (API key, token) | none (`HttpClient`) | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | | Not a target: the app data folder, an offline buffer for the remote targets, a flush when the app goes to the background, the device properties. See [.NET MAUI](maui.md) | Microsoft.Maui.Controls.Core, Microsoft.Maui.Essentials | 1.1.0 |

## OpenTelemetry

`Mafesoft.Logging.Ostrakon.OpenTelemetry` exports the logs over OTLP to an OpenTelemetry Collector, the .NET Aspire dashboard or any OTLP backend (Grafana, Jaeger, Seq, Honeycomb, ...).

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToOpenTelemetry("http://collector:4317"));
```

```json
"Logging": { "Ostrakon": { "File": true, "OpenTelemetry": "http://collector:4317" } }
```

- **Protocol**: gRPC, or HTTP/protobuf when the endpoint uses port 4318 or ends with `/v1/logs`; `o.Protocol` sets it explicitly. For HTTP/protobuf, `/v1/logs` is added to an endpoint without a path.
- **What is exported**: each entry keeps its own timestamp, level, category, event id, message and template; its properties become attributes, the exception text goes to `exception.stacktrace`, and TraceId/SpanId link the log to its trace. The resource carries `service.name`: the application name, or `ServiceName`, or `OTEL_SERVICE_NAME`.
- **Reliability**: each batch is one OTLP request. A failed export (endpoint down, HTTP or gRPC error) throws, so Ostrakon retries the batch and, if the endpoint stays down, opens the circuit and writes to the fallback file, as for every target.

| Option | Default | Description |
|---|---|---|
| `Endpoint` | `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT`, `OTEL_EXPORTER_OTLP_ENDPOINT`, else `http://localhost:4317` | The OTLP endpoint |
| `Protocol` | `OTEL_EXPORTER_OTLP_PROTOCOL`, else from the endpoint | `Grpc` or `HttpProtobuf` |
| `Headers` | `OTEL_EXPORTER_OTLP_HEADERS` | `key1=value1,key2=value2`, e.g. an API key |
| `ServiceName` | `OTEL_SERVICE_NAME`, else the application name | The `service.name` resource attribute |
| `Timeout` | 10 seconds | How long one export may take |

### .NET Aspire

The Aspire AppHost gives each project the dashboard's OTLP endpoint, protocol, API key and service name through the standard `OTEL_*` environment variables. `ToOpenTelemetry()` without an endpoint, or `"OpenTelemetry": true`, reads them, so the logs appear in the dashboard, next to the traces of the same request:

```csharp
builder.Logging.AddOstrakon(o => o.ToFile().ToOpenTelemetry());
```

```json
"Logging": { "Ostrakon": { "File": true, "OpenTelemetry": true } }
```

Outside Aspire, without the variables, the same code exports to `http://localhost:4317`, the default of a local Collector. If the project also uses the Aspire service defaults (`AddServiceDefaults()`), they already export the logs with OpenTelemetry's own provider: keep one of the two to avoid duplicates.

### From configuration alone

`AddOstrakon()` turns on the target from `"OpenTelemetry"` without any code that references the package: the first time Ostrakon meets the key, it loads `Mafesoft.Logging.Ostrakon.OpenTelemetry`, which registers it. With Native AOT or trimming, call `ToOpenTelemetry(...)` in code instead.

## HTTP

`Mafesoft.Logging.Ostrakon.Http` POSTs the logs to a collection endpoint of your own: the server decides where they go. It depends only on `HttpClient`.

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

`"Http": "https://logs.example.com/ingest"` is the short form, without settings. Like every official package, the key works without code that references the package; with Native AOT or trimming, call `ToHttp(...)` in code instead.

- **What is sent**: each batch is one `POST`, `Content-Type: application/json; charset=utf-8`, with a JSON array whose elements are the JSON objects of the JSON Lines files (`timestamp`, `level`, `category`, `eventId`, `eventName`, `message`, `template`, `properties`, `exception`, `traceId`, `spanId`, each only when it has a value), compressed with gzip (`Content-Encoding: gzip`).
- **Reliability**: an answer other than 2xx, a timeout or a network error throws, so Ostrakon retries the batch and, if the endpoint stays down, opens the circuit and writes to the fallback file `HttpTarget-{yyyyMMdd}.jsonl`.
- **The handler**: on Android and iOS the platform's own, which follows the device's proxy and certificates; elsewhere a pooled `SocketsHttpHandler` that renews its connections every 5 minutes.

| Option | Config | Default | Description |
|---|---|---|---|
| `Url` | `Url` | required | The endpoint, `http` or `https` |
| `Headers` | `Headers` (an object) | none | Sent with every request, e.g. `Authorization` or `X-Api-Key` |
| `Compress` | `Compress` | `true` | Compress the body with gzip |
| `Timeout` | `Timeout` (`00:00:10`) | 10 seconds | How long one request may take |

A wrong setting in the configuration is reported in the [self-log](DESIGN.md#reliability) and the target is not turned on.

### The endpoint

Any server that accepts a `POST` with a JSON array will do. In ASP.NET Core the request decompression middleware takes care of gzip:

```csharp
builder.Services.AddRequestDecompression();

app.UseRequestDecompression();
app.MapPost("/ingest", async (HttpRequest request) =>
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

An endpoint on the internet must check who calls it and limit the size of the requests: whoever has the key can write in your logs.
