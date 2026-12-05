# MinimalApi sample

An ASP.NET Core Minimal API that logs with Ostrakon, set up with one line:

```csharp
builder.Logging.AddOstrakon();
```

Targets come from the `Ostrakon` section of `appsettings.json`:

```json
"Ostrakon": {
  "File": true
}
```

Log levels stay in the standard `Logging:LogLevel` section: Ostrakon has no filters of its own. In Development, `appsettings.Development.json` lowers the default level to `Debug`.

## Run it

```bash
dotnet run --project samples/MinimalApi
```

Then call the endpoints:

| Request | What it logs |
|---|---|
| `POST /orders?customer=Anna` | an Information and a Debug entry, both carrying `Customer` from a scope |
| `GET /orders/42` | a source-generated (`[LoggerMessage]`) entry with event id 1001 |
| `GET /fail` | an Error entry with the exception |

Logs are written to `logs/MinimalApi-{yyyyMMdd}.jsonl` in the application folder (`bin/Debug/net10.0/logs` with `dotnet run`), one JSON object per line.

## Try other targets

Add keys to the `Ostrakon` section, no code changes needed:

```json
"Ostrakon": {
  "File": "D:/logs",
  "Console": true
}
```
