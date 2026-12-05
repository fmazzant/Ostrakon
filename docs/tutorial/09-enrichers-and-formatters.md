# 9. Enrichers and formatters

[Tutorial](README.md) · Lesson code: [`Lesson09EnrichersAndFormatters.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson09EnrichersAndFormatters.cs)

Two smaller extension points, after the targets. An **enricher** adds data to every entry, before any target sees it. A **formatter** decides the text of an entry for the targets that write text: the file and the console.

## Enrichers

```csharp
public interface IOstrakonEnricher
{
    void Enrich(LogEntryBuilder entry);
}
```

An enricher runs for every entry, **on the thread that logs**: it sees what that thread sees, the current request, the current user, an `AsyncLocal`. That is its strength, and its cost: keep it fast, and thread-safe. An exception it throws is caught and written to the self-log; the entry is logged anyway.

`entry.Add(name, value)` adds a property **unless one with that name is already there**: the arguments of the message and the scopes ([chapter 3](03-what-an-entry-carries.md)) win over an enricher. `entry.Set` replaces, for the rare enricher that must have the last word.

```csharp
o.Enrich<TenantEnricher>();               // created by the container, with its services
o.Enrich(new VersionEnricher("2.4.1"));   // a ready-made instance
```

Ostrakon adds three enrichers of its own, after yours, so yours can give the same names a different value:

| Property | Value |
|---|---|
| `TraceId`, `SpanId` | From `Activity.Current` ([chapter 10](10-traces-and-spans.md)); they are fields of the entry, not properties |
| `MachineName` | `Environment.MachineName` |
| `Application` | The name of the application of the host, or of the entry assembly without a host |
| `Environment` | `IHostEnvironment.EnvironmentName`, when there is a host |

## Formatters

```csharp
public interface IOstrakonFormatter
{
    void Format(LogEntry entry, TextWriter writer);   // one entry, without the line terminator
}
```

Three come with Ostrakon: `OstrakonFormatters.JsonLines`, the default of the files, `OstrakonFormatters.PlainText`, the default of the console, and `OstrakonFormatters.JsonIndented`, JSON a field per line ([chapter 4](04-the-log-files.md) shows them). A formatter of your own is set in code; it is used from the background, by one target at a time but possibly by several targets at once, so it must keep no state between calls.

```csharp
o.ToFile(f =>
{
    f.Formatter = new SemicolonFormatter();
    f.FileExtension = ".csv";
});
```

Remote targets do not use formatters: each writes the entry in the shape of its destination, an OTLP log record, a row, a JSON document.

## The lesson

A `CurrentTenant` service holds the tenant of the request being served, in an `AsyncLocal`. The `TenantEnricher`, created by the container with that service, adds it to every entry; the `VersionEnricher` adds the same version to all. A file target writes with the `SemicolonFormatter`:

```csharp
public void Format(LogEntry entry, TextWriter writer)
{
    writer.Write(entry.Level);
    writer.Write(';');
    writer.Write(entry.Category);
    writer.Write(';');
    writer.Write(entry.Message);
    writer.Write(';');
    writer.Write(entry.Properties.TryGetValue("Tenant", out var tenant) ? tenant : "-");
}
```

Three entries: one for `contoso`, one for `fabrikam` whose message names another tenant, and one with no tenant. The lesson prints the properties without the built-in ones, then the names of all of them.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 9
```

```text
[INF] Shop.Orders: Order 42 created
  OrderId=42, Tenant=contoso, Version=2.4.1
  every property: OrderId, Tenant, Version, MachineName, Application
[INF] Shop.Orders: Order 7 created for northwind
  OrderId=7, Tenant=northwind, Version=2.4.1
  every property: OrderId, Tenant, Version, MachineName, Application
[WRN] Shop.Orders: Nightly cleanup started
  Version=2.4.1
  every property: Version, MachineName, Application
shop-{today}.csv:
  Information;Shop.Orders;Order 42 created;contoso
  Information;Shop.Orders;Order 7 created for northwind;northwind
  Warning;Shop.Orders;Nightly cleanup started;-
```

- **The first entry** has the tenant of the moment, `contoso`, without the code that logs knowing about tenants.
- **The second** keeps `northwind`, the argument of its message: `Add` did not replace it.
- **The third** has no tenant, because there was none: an enricher may add nothing.
- **The order of the names** is the order they were added: the message, your enrichers, then the built-in ones. There is no `Environment`: the lesson has no host.
- **The file** is in the format of the formatter, with the extension given.

## Try it yourself

- Replace `entry.Add("Tenant", name)` with `entry.Set("Tenant", name)`. What does the second entry say now?
- Make `VersionEnricher` throw. What do the entries hold, and what does the self-log say?
- Give `VersionEnricher` the name `MachineName` instead of `Version`. Which value do the entries keep?
- Write a formatter that writes the properties as `name=value`, separated by spaces, and use it for the console with `ToConsole(c => c.Formatter = ...)`.

## Remember

- An enricher adds properties to every entry, on the thread that logs: keep it fast and thread-safe.
- `Add` never replaces: message arguments and scopes win; your enrichers run before the built-in ones.
- Built-in: `MachineName`, `Application`, `Environment`, and the trace ids.
- A formatter writes one entry as text, for the file and console targets, and keeps no state.

Next: [10. Traces and spans](10-traces-and-spans.md)
