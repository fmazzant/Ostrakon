using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 5: AddOstrakon() in a host, the targets from Logging:Ostrakon in appsettings.json, settings of the file
/// target as an object, code and configuration together, mistakes reported in the self-log.
/// </summary>
public sealed class Lesson05FromAppSettings : ILesson
{
    public int Number => 5;

    public string Title => "From appsettings.json";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();

        // 1. The appsettings.json of the application. The lesson puts it, and the logs, in a folder of its own.
        var logs = Path.Combine(folder.Path, "logs").Replace('\\', '/');
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "appsettings.json"), $$"""
            {
              "Logging": {
                "LogLevel": { "Default": "Information", "Microsoft": "Warning" },
                "Ostrakon": {
                  "File": {
                    "Path": "{{logs}}",
                    "FileName": "shop",
                    "Formatter": "PlainText",
                    "RetainDays": "thirty"
                  },
                  "Seq": "http://seq:5341"
                }
              }
            }
            """, cancellationToken);

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = folder.Path,
            ApplicationName = "Shop",
            EnvironmentName = Environments.Production,
        });

        // 2. Only Ostrakon. One line, AddOstrakon(), reads Logging:Ostrakon; a call with code adds to the same setup.
        builder.Logging.ClearProviders();
        builder.Logging.AddOstrakon();
        builder.Logging.AddOstrakon(o => o.Configure(x => x.FallbackPath = folder.Fallback));

        using (var host = builder.Build())
        {
            var factory = host.Services.GetRequiredService<ILoggerFactory>();
            factory.CreateLogger("Shop.Orders").LogInformation("Order {OrderId} created", 42);
            factory.CreateLogger("Microsoft.EntityFrameworkCore.Database").LogInformation("Executed DbCommand (3ms)");
            factory.CreateLogger("Microsoft.EntityFrameworkCore.Database").LogWarning("A query is slow (2100ms)");
        }

        // 3. The file target, as the section asked: plain text, named shop, in the folder given.
        output.WriteLine("logs/:");
        foreach (var file in folder.Files("logs"))
        {
            output.WriteLine($"  {file}");
            foreach (var line in folder.Lines(Path.Combine("logs", file)))
            {
                output.WriteLine($"    <time> {line[31..]}");
            }
        }

        // 4. What could not be applied is not an exception at startup: it is written in the self-log.
        output.WriteLine("The self-log:");
        foreach (var line in folder.Lines(Path.Combine("fallback", "ostrakon-selflog-{today}.txt")))
        {
            output.WriteLine($"  {line[(line.IndexOf("[Ostrakon]", StringComparison.Ordinal) + 11)..]}");
        }
    }
}
