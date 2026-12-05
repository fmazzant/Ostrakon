using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 4: the file target: the names of the files, plain text, a file per group of levels, a new file at the
/// size limit, the old files deleted.
/// </summary>
public sealed class Lesson04TheLogFiles : ILesson
{
    public int Number => 4;

    public string Title => "The log files";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        string In(string subfolder) => Path.Combine(folder.Path, subfolder);

        // 1. Files left by earlier runs: one expired, written 30 days ago, one of yesterday, and a file of somebody else.
        Directory.CreateDirectory(In("retained"));
        var expired = Path.Combine(In("retained"), "shop-20000101.log");
        var yesterday = Path.Combine(In("retained"), "shop-yesterday.log");
        File.WriteAllText(expired, "old\n");
        File.WriteAllText(yesterday, "recent\n");
        File.WriteAllText(Path.Combine(In("retained"), "notes.txt"), "mine\n");
        File.SetLastWriteTime(expired, DateTime.Now.AddDays(-30));
        File.SetLastWriteTime(yesterday, DateTime.Now.AddDays(-1));
        output.WriteLine($"retained/ before: {string.Join(", ", folder.Files("retained"))}");

        // 2. Four file targets, each in a folder of its own. Every target gets every entry.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x => x.FallbackPath = folder.Fallback)
            .ToFile(f =>
            {
                f.Path = In("plain");
                f.FileName = "shop";
                f.Formatter = OstrakonFormatters.PlainText;     // readable lines, .log
            })
            .ToFile(f =>
            {
                f.Path = In("split");
                f.FileName = "shop";
                f.SplitByLevel = true;                          // -error, -warning, -info
            })
            .ToFile(f =>
            {
                f.Path = In("rolled");
                f.FileName = "shop";
                f.Formatter = OstrakonFormatters.PlainText;
                f.MaxFileSizeBytes = 200;                       // a new file before the next line would pass 200 bytes
            })
            .ToFile(f =>
            {
                f.Path = In("retained");
                f.FileName = "shop";
                f.Formatter = OstrakonFormatters.PlainText;
                f.RetainDays = 7;                               // the default: files older than 7 days are deleted
            }))))
        {
            var orders = logging.CreateLogger("Shop.Orders");
            for (var order = 1; order <= 4; order++)
            {
                orders.LogInformation("Order {OrderId} created", order);
            }

            orders.LogWarning("Stock of {Product} is low", "pens");
            orders.LogError("Payment for order {OrderId} failed", 3);
        }

        // 3. Plain text: local time, a short level, the category, the message. The lesson hides the time.
        output.WriteLine("plain/:");
        foreach (var file in folder.Files("plain"))
        {
            output.WriteLine($"  {file}");
            foreach (var line in folder.Lines(Path.Combine("plain", file)))
            {
                output.WriteLine($"    <time> {line[31..]}");
            }
        }

        // 4. One file per group of levels, each rolled on its own.
        output.WriteLine("split/:");
        foreach (var file in folder.Files("split"))
        {
            output.WriteLine($"  {file}  {folder.Lines(Path.Combine("split", file)).Length} lines");
        }

        // 5. The size limit: a new file, numbered, on the same day.
        output.WriteLine("rolled/:");
        foreach (var file in folder.Files("rolled"))
        {
            output.WriteLine($"  {file}  {folder.Lines(Path.Combine("rolled", file)).Length} lines");
        }

        // 6. At the start the target deleted its own expired files, and only those.
        output.WriteLine($"retained/ after: {string.Join(", ", folder.Files("retained"))}");
    }
}
