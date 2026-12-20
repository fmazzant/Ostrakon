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

Logs are written to `logs/MinimalApi-{yyyyMMdd}.jsonl` in the application folder (`bin/Debug/net10.0/logs` with `dotnet run`), one JSON object per line.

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
