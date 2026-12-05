# Targets

The core package has no dependencies beyond `Microsoft.Extensions.*`. Each remote target is a separate package, so you only download what you use. Every target has one required parameter; everything else has a default.

| Package | Method | Config key | Defaults | Dependency | Version |
|---|---|---|---|---|---|
| `Mafesoft.Logging.Ostrakon` | `ToFile()`, `ToConsole()` | `File`, `Console` | `./logs/{app}-{yyyyMMdd}.jsonl`, rolled daily or at 10 MB, kept 7 days | none | 1.0.0 |
| `Mafesoft.Logging.Ostrakon.OpenTelemetry` | `ToOpenTelemetry(endpoint)` | `OpenTelemetry` | OTLP log export with TraceId/SpanId correlation | OpenTelemetry.Exporter.OpenTelemetryProtocol | 1.1.0 |
| `Mafesoft.Logging.Ostrakon.AzureTable` | `ToAzureTable(conn)` | `AzureTable` | Table `OstrakonLogs`; PartitionKey = `yyyyMMdd`, RowKey = inverted ticks (newest first) | Azure.Data.Tables | 1.2.0 |
| `Mafesoft.Logging.Ostrakon.Cosmos` | `ToCosmos(conn)` | `Cosmos` | Database `ostrakon`, container `logs`, partition `/day`, TTL 30 days | Microsoft.Azure.Cosmos | 1.2.0 |
| `Mafesoft.Logging.Ostrakon.SqlServer` | `ToSqlServer(conn)` | `SqlServer` | Table `OstrakonLogs` created if missing; writes with `SqlBulkCopy` | Microsoft.Data.SqlClient | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.PostgreSql` | `ToPostgreSql(conn)` | `PostgreSql` | Table `ostrakon_logs` created if missing; properties in a `jsonb` column; binary `COPY` | Npgsql | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.MySql` | `ToMySql(conn)` | `MySql` | Table `ostrakon_logs` created if missing; properties in a `JSON` column; multi-row `INSERT` | MySqlConnector | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.Sqlite` | `ToSqlite(path)` | `Sqlite` | File `./logs/ostrakon.db`; WAL mode; one transaction per batch | Microsoft.Data.Sqlite | 1.3.0 |
| `Mafesoft.Logging.Ostrakon.Http` | `ToHttp(url)` | `Http` | POSTs gzip-compressed JSON batches to a collection endpoint; optional auth header | none (`HttpClient`) | 1.4.0 |
| `Mafesoft.Logging.Ostrakon.Maui` | `UseMauiDefaults()` | | Offline buffer in `AppDataDirectory`, flush when the app goes to background, device enricher | Microsoft.Maui.Essentials | 1.4.0 |

Under consideration, following the same idea of one required parameter: `ToBlob`, `ToElastic`, `ToSeq`.

The projects of the planned packages already exist in `src/` as empty placeholders; they are filled in and published in the version shown.

## Relational databases *(planned, 1.3.0)*

The four SQL targets will share a `RelationalTarget` base class in the core package, built only on `System.Data.Common`. Each package adds its driver and a *dialect*: the table creation script and the fastest way to write a batch to that database. Supporting another relational database (Oracle, MariaDB, ...) means writing only the dialect.

All database targets use the same columns, so logs can be queried the same way everywhere:

```
Id | Timestamp | Level | Category | EventId | Message | Template
   | Properties (JSON) | Exception | TraceId | SpanId | MachineName | Application
```

## Preview: several targets at once

Once the packages are out, a typical server setup looks like this, in code or from configuration:

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()
    .ToAzureTable(cfg["Storage"])
    .ToCosmos(cfg["Cosmos"], minLevel: LogLevel.Warning)
    .ToOpenTelemetry("http://collector:4317"));
```

```json
"Logging": {
  "Ostrakon": {
    "File": true,
    "AzureTable": "DefaultEndpointsProtocol=https;AccountName=...",
    "PostgreSql": "Host=db;Database=app;Username=...;Password=...",
    "OpenTelemetry": "http://collector:4317"
  }
}
```
