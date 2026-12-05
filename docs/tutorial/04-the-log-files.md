# 4. The log files

[Tutorial](README.md) · Lesson code: [`Lesson04TheLogFiles.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson04TheLogFiles.cs)

The file target is the one most applications start from, and the one that must work with no settings at all. Its defaults:

| Setting | Default | What it does |
|---|---|---|
| `Path` | `logs` | The folder; a relative path is resolved against the folder of the application |
| `FileName` | the application name | The first part of the names: `{FileName}-{yyyyMMdd}.jsonl` |
| `FileExtension` | `.jsonl` for JSON Lines, `.log` otherwise | |
| `Formatter` | `OstrakonFormatters.JsonLines` | Or `OstrakonFormatters.PlainText`, or one of your own ([chapter 9](09-enrichers-and-formatters.md)) |
| `MaxFileSizeBytes` | 10 MB | A new file before the current one would pass it; zero or less: no limit |
| `RetainDays` | 7 | Older files are deleted; zero or less keeps them all |
| `SplitByLevel` | `false` | A file per group of levels: `-error`, `-warning`, `-info` |

## A file a day, and a new one at the size limit

The date in the name is the **local** date of the entry, the day a person would look for. At midnight the target opens the file of the new day; an entry logged at 23:59:59.999 and written a moment later stays in the old one. When a file would pass `MaxFileSizeBytes`, the next lines go to `{FileName}-{yyyyMMdd}_001`, then `_002`, and so on; after a restart, the target skips the files of the day that are already full.

## Old files

At the start, and at every new day, the target deletes **its own** files older than `RetainDays`: those whose name starts with `{FileName}-` and ends with its extension, judged by the time they were last written. Any other file in the folder is left alone, and so is the file it is writing.

## Plain text

`OstrakonFormatters.PlainText` writes a line a person reads without a tool:

```text
2026-12-05 13:45:01.123 +01:00 [INF] Shop.Orders: Order 42 created
```

Local time with its offset, a level of three letters, the category, the message; an exception follows on the next lines. The properties are not written: they are in the message already, and a file meant for a person should not repeat them. When a program reads the files, keep JSON Lines.

## A file per group of levels

`SplitByLevel = true` writes three files a day instead of one: `-error` for `Error` and `Critical`, `-warning`, `-info` for the rest. Each has its own size limit and its own numbering. The error file of a quiet day stays small, and whoever is on call opens that first.

## Files read while they are written

The files are opened for writing with sharing for reading and deleting: `tail -f`, `Get-Content -Wait`, an editor or a log shipper can read them while the application runs. If somebody empties or deletes the file, the target notices it before its next batch and starts again from the beginning of the file, without filling the gap with zeros.

## The lesson

Four file targets in one `AddOstrakon`, each in a folder of its own, so the same six entries are written four ways:

```csharp
.ToFile(f => { f.Path = In("plain");    f.FileName = "shop"; f.Formatter = OstrakonFormatters.PlainText; })
.ToFile(f => { f.Path = In("split");    f.FileName = "shop"; f.SplitByLevel = true; })
.ToFile(f => { f.Path = In("rolled");   f.FileName = "shop"; f.Formatter = OstrakonFormatters.PlainText; f.MaxFileSizeBytes = 200; })
.ToFile(f => { f.Path = In("retained"); f.FileName = "shop"; f.Formatter = OstrakonFormatters.PlainText; f.RetainDays = 7; })
```

Before it starts, the lesson puts three files in `retained/`: `shop-20000101.log`, last written 30 days ago, `shop-yesterday.log`, written yesterday, and `notes.txt`. It prints the time of the plain text lines as `<time>`.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 4
```

```text
retained/ before: notes.txt, shop-20000101.log, shop-yesterday.log
plain/:
  shop-{today}.log
    <time> [INF] Shop.Orders: Order 1 created
    <time> [INF] Shop.Orders: Order 2 created
    <time> [INF] Shop.Orders: Order 3 created
    <time> [INF] Shop.Orders: Order 4 created
    <time> [WRN] Shop.Orders: Stock of pens is low
    <time> [ERR] Shop.Orders: Payment for order 3 failed
split/:
  shop-{today}-error.jsonl  1 lines
  shop-{today}-info.jsonl  4 lines
  shop-{today}-warning.jsonl  1 lines
rolled/:
  shop-{today}.log  3 lines
  shop-{today}_001.log  2 lines
  shop-{today}_002.log  1 lines
retained/ after: notes.txt, shop-yesterday.log, shop-{today}.log
```

- **`plain/`**: one readable line per entry, `.log` because the format is not JSON.
- **`split/`**: four information entries, one warning, one error, each in its file.
- **`rolled/`**: a plain text line here is about 65 bytes, so three fit in 200; the fourth starts `_001`. The size of each line decides how many go in a file, never half a line.
- **`retained/`**: the file of 30 days ago is gone; the one of yesterday, and `notes.txt`, which is not the target's, are still there.

## Try it yourself

- Set `RetainDays = 0` for `retained/`. Which files survive?
- Set `MaxFileSizeBytes = 1`. How many files does `rolled/` get, and why is no file empty?
- Give two targets the same folder and the same `FileName`. What happens, and why is a different `FileName` for each enough?
- While the tutorial is stopped at a breakpoint after the first batch, open the file with an editor, empty it and save. What does the file hold at the end?

## Remember

- Defaults: `./logs`, the application name, JSON Lines, a file a day, a new one at 10 MB, 7 days kept.
- The target deletes only its own expired files, at the start and at every new day.
- `PlainText` is for people, `JsonLines` for programs; `SplitByLevel` keeps errors in a file of their own.
- The files can be read, followed and emptied while the application writes them.

Next: [5. From appsettings.json](05-from-appsettings.md)
