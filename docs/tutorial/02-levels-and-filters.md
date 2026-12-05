# 2. Levels and filters

[Tutorial](README.md) · Lesson code: [`Lesson02LevelsAndFilters.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson02LevelsAndFilters.cs)

Six levels, from `Trace` to `Critical`. Which of them reach the files is a question every logging library answers, and most answer it with a configuration of their own: `MinimumLevel` and overrides in Serilog, rules in NLog. Ostrakon has **none**. The levels are decided where .NET already decides them, in the `Logging:LogLevel` section, the same for every provider.

## The standard levels

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information", "Shop.Payments": "Debug" }
  }
}
```

`Default` is the minimum for every category; a longer name wins over a shorter one, so `Shop.Payments` logs from `Debug`, and so does `Shop.Payments.Cards`. MEL applies these filters **before** calling the providers: an entry below the minimum is never built, and `logger.IsEnabled(LogLevel.Debug)` is `false` at almost no cost. Ostrakon never sees it.

## A filter for Ostrakon only

The section of a provider, inside `Logging`, can have a `LogLevel` of its own, which applies to that provider only. Ostrakon's section is `Logging:Ostrakon`, so:

```json
{
  "Logging": {
    "LogLevel": { "Default": "Information" },
    "Ostrakon": {
      "LogLevel": { "Shop.Audit": "Warning" }
    }
  }
}
```

keeps the information entries of `Shop.Audit` out of Ostrakon's targets, while the console provider, Application Insights or any other one still receive them. It is standard MEL too: the same works for `Logging:Console:LogLevel`.

## A filter for one target

The last filter is Ostrakon's own, and it is the only one: every `To...` method takes a `minLevel`. It does not replace the levels above, it adds to them: a target receives the entries MEL let through, from its `minLevel` up.

```csharp
builder.Logging.AddOstrakon(o => o
    .ToFile()                                        // everything MEL lets through
    .ToOpenTelemetry(minLevel: LogLevel.Warning));   // only warnings, errors and critical entries
```

Why one per target and not per category? Because the question it answers is about the destination, not the code: a pager wants only errors, a cheap file wants everything, a paid service somewhere in between.

## The lesson

The lesson reads the two sections above, merged, from a JSON text, as `appsettings.json` would give them:

```csharp
l.AddConfiguration(configuration.GetSection("Logging"));
l.AddProvider(other);                                   // another provider, next to Ostrakon
l.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = folder.Fallback)
    .To(everything)                                     // every entry MEL lets through
    .To(errors, minLevel: LogLevel.Error));             // only Error and Critical
```

`AddConfiguration` is what a host does with the `Logging` section. `everything` and `errors` are two `ListTarget`s, a target of the lessons that keeps what it receives ([chapter 8](08-a-target-of-your-own.md) writes targets); `other` is a minimal provider that is not Ostrakon. Then it logs six entries in three categories.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 2
```

```text
Target 'everything' (no minLevel):
  [INF] Shop.Orders: Order 42 created
  [DBG] Shop.Payments: Card authorized for order 42
  [WRN] Shop.Audit: Anna failed to sign in 3 times
  [ERR] Shop.Orders: Payment for order 43 failed
Target 'errors' (minLevel: Error):
  [ERR] Shop.Orders: Payment for order 43 failed
Another provider, same Logging section:
  [INF] Shop.Orders: Order 42 created
  [DBG] Shop.Payments: Card authorized for order 42
  [INF] Shop.Audit: Anna signed in
  [WRN] Shop.Audit: Anna failed to sign in 3 times
  [ERR] Shop.Orders: Payment for order 43 failed
```

- **`Cart recalculated`**, a debug entry of `Shop.Orders`, is nowhere: `Default` is `Information`, and MEL stopped it for every provider.
- **`Card authorized`** is a debug entry too, but of `Shop.Payments`, whose minimum is `Debug`: everybody has it.
- **`Anna signed in`** reached the other provider only: `Logging:Ostrakon:LogLevel` stopped it for Ostrakon.
- **The `errors` target** has one entry: its `minLevel` filtered the rest after MEL.

## Try it yourself

- Move `"Shop.Audit": "Warning"` from `Logging:Ostrakon:LogLevel` to `Logging:LogLevel`. Who loses `Anna signed in` now?
- Add `"Shop": "Debug"` to `Logging:LogLevel`. Which entries appear, and why does `Shop.Payments` not need its own line any more?
- Give `everything` a `minLevel: LogLevel.Warning`. What does it hold, and has anything changed for the other provider?
- Set `"Default": "None"` in `Logging:Ostrakon:LogLevel`. What does Ostrakon still write?

## Remember

- The levels live in `Logging:LogLevel`, as for every provider: Ostrakon has no filtering system of its own.
- `Logging:Ostrakon:LogLevel` filters Ostrakon only, with the standard rules.
- `minLevel` on a `To...` method filters one target, after MEL.

Next: [3. What an entry carries](03-what-an-entry-carries.md)
