# 11. OpenTelemetry and .NET Aspire

[Tutorial](README.md) · Lesson code: [`Lesson11OpenTelemetry.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson11OpenTelemetry.cs) · Package: `Mafesoft.Logging.Ostrakon.OpenTelemetry`

OpenTelemetry is the common language of observability: traces, metrics and logs, sent with one protocol, **OTLP**, to a collector or to any backend that speaks it (Grafana, Jaeger, Seq, Honeycomb, Elastic, the cloud ones). The OpenTelemetry target sends Ostrakon's logs there, next to the traces of [chapter 10](10-traces-and-spans.md).

```bash
dotnet add package Mafesoft.Logging.Ostrakon.OpenTelemetry
```

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToOpenTelemetry("http://collector:4317"));
```

```json
"Logging": { "Ostrakon": { "File": true, "OpenTelemetry": "http://collector:4317" } }
```

## What is sent

- **One request per batch.** Each batch of [chapter 6](06-batches-flush-and-shutdown.md) is one OTLP export: a hundred entries, one request.
- **Each entry as a log record**, with its own timestamp, level, category, event id, message and template; its properties become attributes, the exception goes to `exception.stacktrace`, and `TraceId` and `SpanId` are the trace context of the record.
- **The resource** carries `service.name`: `ServiceName`, or the `OTEL_SERVICE_NAME` variable, or the name of the application.

## gRPC or HTTP

OTLP has two transports. Port **4317** is gRPC, **4318** HTTP/protobuf, by convention. The target chooses from the endpoint: HTTP/protobuf when the port is 4318 or the path ends with `/v1/logs`, gRPC otherwise; `Protocol` chooses explicitly. For HTTP, `/v1/logs` is added to an endpoint without a path.

| Option | Default | What it does |
|---|---|---|
| `Endpoint` | `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT`, `OTEL_EXPORTER_OTLP_ENDPOINT`, else `http://localhost:4317` | Where the logs go |
| `Protocol` | `OTEL_EXPORTER_OTLP_PROTOCOL`, else from the endpoint | `Grpc` or `HttpProtobuf` |
| `Headers` | `OTEL_EXPORTER_OTLP_HEADERS` | `key1=value1,key2=value2`, e.g. an API key |
| `ServiceName` | `OTEL_SERVICE_NAME`, else the application name | The `service.name` of the resource |
| `Timeout` | 10 seconds | How long one export may take |

## .NET Aspire

An Aspire AppHost gives each of its projects the address of its dashboard, the protocol, the API key and the name of the service, in the **standard `OTEL_*` variables**. `ToOpenTelemetry()` without an endpoint, or `"OpenTelemetry": true`, reads them:

```csharp
builder.Logging.AddOstrakon(o => o.ToFile().ToOpenTelemetry());
```

The logs appear in the dashboard, next to the traces of the same request. Outside Aspire, without the variables, the same line exports to `http://localhost:4317`, where a local collector listens by default. If the project also uses the Aspire service defaults (`AddServiceDefaults()`), they already export the logs with OpenTelemetry's own provider: keep one of the two, or every line appears twice.

## A collector that does not answer

A failed export, the endpoint down or an error answered, **throws**: the batch gets the retries, the circuit breaker and the fallback file of [chapter 7](07-when-a-target-fails.md), as for any target. The fallback file is `OpenTelemetryTarget-{yyyyMMdd}.jsonl`.

## The lesson

A small OTLP receiver on a free local port stands for the collector: it keeps the body of every request. It does not decode Protobuf; strings travel in it as UTF-8, so the lesson looks for them among the bytes. The lesson prints `<port>` for the port, which changes at every run.

1. `ToOpenTelemetry(endpoint + "v1/logs", t => t.ServiceName = "shop")`: two entries, a flush.
2. `ToOpenTelemetry()`, with `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_PROTOCOL` and `OTEL_SERVICE_NAME` set as an AppHost sets them.
3. The receiver answers every export with an error; one retry, 10 ms apart.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 11
```

```text
A collector listens on http://127.0.0.1:<port>
ToOpenTelemetry(endpoint):
  1 request: POST /v1/logs application/x-protobuf
  service.name shop: True
  "Order 42 created for Anna": True
  "Stock of pens is low": True
ToOpenTelemetry(), from the OTEL_* variables:
  1 request: POST /v1/logs application/x-protobuf
  service.name shop-api: True
  "Order 43 created for Ben": True
The collector refused 2 requests
  fallback: Payment for order 44 failed
```

- **One request** for the two entries of the first step: a batch is one export. The path `/v1/logs` made it HTTP/protobuf.
- **From the variables**: the endpoint, the protocol and the name of the service came from the environment, as in an Aspire project; the code had none of them.
- **Refused**: two requests, the attempt and its retry, then the entry in the fallback file, where nothing is lost.

## Try it yourself

- Remove `/v1/logs` from the endpoint of the first step. Which protocol does the target choose, and what happens with a receiver that speaks HTTP/1.1 only?
- Set `OTEL_EXPORTER_OTLP_HEADERS` to `x-api-key=secret` in the second step and print the headers of the request in the receiver.
- Run a real collector, or the Aspire dashboard in a container, `docker run --rm -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard`, and point `samples/MinimalApi` at it with `"OpenTelemetry": "http://localhost:4317"`.

## Remember

- `ToOpenTelemetry(endpoint)` exports over OTLP, gRPC or HTTP/protobuf, one request per batch.
- Without an endpoint it reads the standard `OTEL_*` variables: in a .NET Aspire project, nothing else is needed.
- Properties become attributes; `TraceId` and `SpanId` link each log to its trace.
- A failed export is retried, then saved in the fallback file, as for every target.

This is the last chapter for version 1.0.0. The next ones arrive with the next packages: the HTTP target and MAUI (1.1.0), Azure Table and Cosmos DB (1.2.0), the relational databases (1.3.0). See the [issues](https://github.com/fmazzant/Ostrakon/issues).
