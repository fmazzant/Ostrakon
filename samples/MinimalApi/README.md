# MinimalApi sample

An ASP.NET Core Minimal API that logs with Ostrakon, set up with one line:

```csharp
builder.Logging.AddOstrakon();
```

Targets come from the `Logging:Ostrakon` section of `appsettings.json`:

```json
"Logging": {
  "LogLevel": { ... },
  "Ostrakon": {
    "File": true
  }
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
| `POST /ingest` | the entries sent by another application with `ToHttp`, logged again in the category `Ingest` |

Logs are written to `logs/MinimalApi-{yyyyMMdd}.jsonl` in the application folder (`bin/Debug/net10.0/logs` with `dotnet run`), one JSON object per line.

## A collection endpoint

`POST /ingest` receives the logs that [`samples/MauiSample`](../MauiSample), or any application, sends with the HTTP
target: one request per batch, a JSON array compressed with gzip, the key `sample-key` in the `X-Api-Key` header
(`Ingest:ApiKey` in `appsettings.json`). The request decompression middleware takes care of gzip, and
[`Ingest.cs`](Ingest.cs) logs every entry again through the server's own logger, with the platform and the session of
the app:

```text
[INF] Ingest: MauiSample.MainPage: Button pressed 1 times on Android (Android, session 3f2b...)
```

To try it from this machine, with the endpoint running:

```csharp
builder.Logging.AddOstrakon(o => o.ToHttp("http://localhost:5224/ingest", h => h.Headers["X-Api-Key"] = "sample-key"));
```

A real endpoint keeps its key with its secrets, uses HTTPS and limits the size and the rate of the requests. See
[Targets](../../docs/targets.md#http).

## Change the configuration

Add keys to the `Logging:Ostrakon` section, no code changes needed. The core package has the keys `File` (`true` or a folder) and `Console`; each target package adds its own, such as `Http`, see [Targets](../../docs/targets.md):

```json
"Logging": {
  "Ostrakon": {
    "File": "D:/logs",
    "Console": true
  }
}
```

`LogLevel` inside the section filters Ostrakon only. This writes warnings and errors to the files, while the other providers still get every Information entry:

```json
"Logging": {
  "LogLevel": { "Default": "Information" },
  "Ostrakon": {
    "LogLevel": { "Default": "Warning" },
    "File": true
  }
}
```

Every option is described in [Configuration](../../docs/configuration.md).
