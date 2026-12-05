# 3. What an entry carries

[Tutorial](README.md) · Lesson code: [`Lesson03WhatAnEntryCarries.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson03WhatAnEntryCarries.cs)

A log call becomes a `LogEntry`, built on the thread that logs and never changed afterwards. Every target receives the same object: the file writes it as JSON, OpenTelemetry as a log record, a database will write it as a row. Knowing what is in it is knowing what each of them can store.

```csharp
public sealed record LogEntry(
    DateTimeOffset Timestamp,       // UTC
    LogLevel       Level,
    string         Category,        // e.g. "Shop.Orders"
    EventId        EventId,
    string         Message,         // already formatted
    string?        Template,        // e.g. "Order {OrderId} created"
    IReadOnlyDictionary<string, object?> Properties,  // message arguments, scopes, enrichers
    string?        Exception,       // exception.ToString()
    string?        TraceId,         // from Activity.Current
    string?        SpanId);
```

## Where the properties come from

- **The arguments of the message.** Each hole of the template, `{OrderId}`, takes the argument in its position and becomes a property with that name and the argument's own value: a `decimal` stays a `decimal`.
- **The scopes.** `logger.BeginScope(...)` adds data to every entry logged inside it, on that flow of code. A dictionary, or any list of name-value pairs, adds properties; any other object is kept as text, in the property `Scope`, a list from the outermost scope to the innermost.
- **The enrichers**, which add the same data to every entry ([chapter 9](09-enrichers-and-formatters.md)).

When two of them give the same name, the **closest to the call wins**: an argument of the message wins over a scope, an inner scope over an outer one, and both over an enricher.

## The exception and the event id

`logger.LogError(ex, "...")` keeps `ex.ToString()`: the type, the message, the stack trace and the inner exceptions, as text. It is text on purpose: a target that writes to another machine cannot send a .NET object, and the stack trace is what a person needs.

The **event id** is a number, and optionally a name, given by the code that logs. MEL's own `[LoggerMessage]` attribute gives one to each method it generates, with the method's name:

```csharp
private static partial class Log
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Order {OrderId} shipped with {Carrier}")]
    public static partial void OrderShipped(ILogger logger, int orderId, string carrier);
}
```

The compiler writes the method: no boxing of the arguments, no message built when the level is off. Ostrakon receives its entries like any other, with the template and the event id; the analyzers suggest it for code that logs often (rule CA1848), and so does Microsoft.

## The lesson

```csharp
logger.LogInformation("Order {OrderId} created for {Customer}, total {Total}", 42, "Anna", 19.90m);

using (logger.BeginScope(new Dictionary<string, object?> { ["RequestId"] = "r-7", ["OrderId"] = 0 }))
using (logger.BeginScope("checkout"))
{
    logger.LogInformation("Order {OrderId} paid", 42);   // the argument wins over the scope
}

logger.LogError(ex, "Payment for order {OrderId} failed", 43);

Log.OrderShipped(logger, 42, "BRT");
```

A `ListTarget` keeps the four entries, and the lesson prints what each one carries. Of the exception it prints the first line; the entry has the whole text.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 3
```

```text
[INF] Shop.Orders: Order 42 created for Anna, total 19.90
  template:   Order {OrderId} created for {Customer}, total {Total}
  properties: OrderId=42, Customer=Anna, Total=19.90
[INF] Shop.Orders: Order 42 paid
  template:   Order {OrderId} paid
  properties: RequestId=r-7, OrderId=42, Scope=[checkout]
[ERR] Shop.Orders: Payment for order 43 failed
  template:   Payment for order {OrderId} failed
  properties: OrderId=43
  exception:  System.TimeoutException: The payment gateway did not answer.
[INF] Shop.Orders: Order 42 shipped with BRT
  template:   Order {OrderId} shipped with {Carrier}
  properties: OrderId=42, Carrier=BRT
  event:      1001 OrderShipped
Total is a Decimal
```

- The second entry has **`OrderId=42`**, not the `0` of its scope: the argument is closer to the call. `RequestId` comes from the scope, and the text scope is in `Scope`.
- The third entry keeps its exception apart from its message: the message stays short and the same for every failure, the exception has the details.
- The fourth entry is a call like the others for Ostrakon, with its event id and name.
- The properties of the built-in enrichers, `MachineName` and `Application`, are on every entry too: the lessons do not print them.

## Try it yourself

- Log `"Order {OrderId} created", 42` and then `"Order {Id} created", 42`. Same message, different template and property name: which one would you rather search for?
- Write the message as an interpolated string, `logger.LogInformation($"Order {order} created")`. What are the template and the properties now?
- Add `["OrderId"] = 0` to a scope around `Log.OrderShipped`. Which value does the entry keep?
- Throw an exception with an inner one, `new InvalidOperationException("outer", new TimeoutException("inner"))`, and print the whole `entry.Exception`.

## Remember

- Every target receives the same immutable `LogEntry`: message, template, properties, exception, event id, trace ids.
- Properties come from the message arguments, the scopes and the enrichers; the closest to the call wins.
- The exception is kept whole, as text.
- `[LoggerMessage]` works unchanged, with its event id and name.

Next: [4. The log files](04-the-log-files.md)
