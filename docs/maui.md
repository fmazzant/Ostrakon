# .NET MAUI

Reference · [Design document](DESIGN.md) · Sample: [`samples/MauiSample`](../samples/MauiSample)

MAUI uses the same `Microsoft.Extensions.Logging`, so Ostrakon is set up in `MauiProgram.cs` just like in a server app. The scenario is different: logs are produced on scattered devices and often need to be collected on a central server.

## The core package

The core package works in MAUI apps, with two adjustments that [`samples/MauiSample`](../samples/MauiSample) shows:

- **A writable folder.** On Android and iOS the application folder is read-only, so the files and the fallback go to `FileSystem.AppDataDirectory`.
- **A flush when the app goes to background.** iOS and Android can suspend or kill the app without warning: flush when the window is stopped or destroyed.

```csharp
var logFolder = Path.Combine(FileSystem.AppDataDirectory, "logs");
builder.Logging.AddOstrakon(o => o
    .Configure(x => x.FallbackPath = Path.Combine(logFolder, "fallback"))
    .ToFile(f => f.Path = logFolder));
```
