# 10. Traces and spans

[Tutorial](README.md) · Lesson code: [`Lesson10TracesAndSpans.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson10TracesAndSpans.cs)

A request to an API logs ten lines, in three classes, while a hundred other requests log theirs. Which lines belong to the request that failed? The answer of .NET is **distributed tracing**: every request is a **trace**, every step of it a **span**, and `System.Diagnostics.Activity` is the span being executed. ASP.NET Core starts one for every request, `HttpClient` for every call, and the trace id travels to the next service in the `traceparent` header.

Ostrakon puts the ids of `Activity.Current` on every entry, in two fields of their own:

- **`TraceId`**: the same for every entry of a request, across every service it passes through;
- **`SpanId`**: the step of the request the entry was logged in.

With them, the lines of one request are found with one query, and a tool that shows traces (the Aspire dashboard, Jaeger, Grafana) shows each log next to its span. Nothing has to be configured: the ids are read when the entry is built, on the thread that logs.

The ids are in W3C format, the one of OpenTelemetry and of .NET by default: 32 hexadecimal digits for a trace, 16 for a span. An application still on the older hierarchical format gets its root id as `TraceId` and the whole id as `SpanId`.

## The lesson

An application with ASP.NET Core and OpenTelemetry tracing does not write the first part: the activities are started for it. The lesson starts them itself, with an `ActivitySource` and a listener that wants them:

```csharp
using var source = new ActivitySource("Shop");
using var listener = new ActivityListener
{
    ShouldListenTo = s => s.Name == "Shop",
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
};
ActivitySource.AddActivityListener(listener);
```

Then it logs once outside any activity, and three times inside a request, one of them inside a child span:

```csharp
logger.LogInformation("Service started");

using (var request = source.StartActivity("POST /orders"))
{
    logger.LogInformation("Order {OrderId} created", 42);

    using (var payment = source.StartActivity("charge card"))
    {
        logger.LogInformation("Card charged for order {OrderId}", 42);
    }

    logger.LogInformation("Order {OrderId} confirmed", 42);
}
```

The ids are random at every run: the lesson prints the activity each one comes from instead.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 10
```

```text
[INF] Shop.Orders: Service started
  TraceId: none
  SpanId:  none
[INF] Shop.Orders: Order 42 created
  TraceId: the trace of the request
  SpanId:  the span of the request
[INF] Shop.Orders: Card charged for order 42
  TraceId: the trace of the request
  SpanId:  the span of the payment
[INF] Shop.Orders: Order 42 confirmed
  TraceId: the trace of the request
  SpanId:  the span of the request
A W3C trace id is 32 hex digits, a span id 16
```

- **Outside a request**, there is no activity and no id: the fields are empty, not invented.
- **The three entries of the request** share its trace id: one query finds them all.
- **The payment** has its own span id: a tool that shows traces puts that line under the step "charge card", the others under the request.
- **After the child span ends**, `Activity.Current` is the request again, and so is the span id of the last entry.

## In the files and beyond

The JSON Lines formatter writes `traceId` and `spanId` on every entry that has them. The OpenTelemetry target ([chapter 11](11-opentelemetry-and-aspire.md)) sends them as the trace context of the log record, which is what links a log to its trace in a backend. The database targets will have a column for each.

## Try it yourself

- Remove the listener. Which entries have ids now, and why? (`StartActivity` returns `null` when nobody listens.)
- Write the entries to a file with `ToFile` and look for `traceId` in the lines.
- Start an activity with `new Activity("job").Start()` instead of the source, after setting `Activity.DefaultIdFormat = ActivityIdFormat.Hierarchical`. What do `TraceId` and `SpanId` hold?
- Add an `IOstrakonEnricher` that sets `entry.TraceId` itself. Who wins, and why? ([Chapter 9](09-enrichers-and-formatters.md): your enrichers run first.)

## Remember

- Every entry carries `TraceId` and `SpanId` from `Activity.Current`, with no configuration.
- The trace id is the same for every entry of a request, the span id tells its step.
- Without an activity the fields are empty.
- File, OpenTelemetry and database targets keep them, so logs and traces are found together.

Next: [11. OpenTelemetry and .NET Aspire](11-opentelemetry-and-aspire.md)
