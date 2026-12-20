using Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

namespace Mafesoft.Logging.Ostrakon.Tutorial;

/// <summary>Lists and runs the tutorial lessons from the command line.</summary>
public static class TutorialRunner
{
    /// <summary>Every lesson, in chapter order.</summary>
    public static IReadOnlyList<ILesson> Lessons { get; } =
    [
        new Lesson01AFirstLog(),
        new Lesson02LevelsAndFilters(),
        new Lesson03WhatAnEntryCarries(),
        new Lesson04TheLogFiles(),
        new Lesson05FromAppSettings(),
        new Lesson06BatchesAndFlush(),
        new Lesson07WhenATargetFails(),
        new Lesson08ATargetOfYourOwn(),
        new Lesson09EnrichersAndFormatters(),
        new Lesson10TracesAndSpans(),
        new Lesson11OpenTelemetry(),
        new Lesson12ShippingLogsToAServer(),
    ];

    /// <summary>Runs the lessons named in <paramref name="args"/>: a number, <c>all</c>, or nothing to list them.</summary>
    /// <returns>The process exit code: 0 on success, 1 on a wrong argument.</returns>
    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0)
        {
            PrintUsage(output);
            return 0;
        }

        IEnumerable<ILesson> selected;
        if (string.Equals(args[0], "all", StringComparison.OrdinalIgnoreCase))
        {
            selected = Lessons;
        }
        else if (int.TryParse(args[0], out var number) && Lessons.FirstOrDefault(l => l.Number == number) is { } lesson)
        {
            selected = [lesson];
        }
        else
        {
            await output.WriteLineAsync($"Unknown lesson '{args[0]}'.");
            PrintUsage(output);
            return 1;
        }

        foreach (var lesson in selected)
        {
            await output.WriteLineAsync($"=== {lesson.Number}. {lesson.Title} ===");
            await lesson.RunAsync(output, cancellationToken);
            await output.WriteLineAsync();
        }

        return 0;
    }

    private static void PrintUsage(TextWriter output)
    {
        output.WriteLine("Usage: dotnet run --project samples/Ostrakon.Tutorial -- <lesson number | all>");
        output.WriteLine();
        foreach (var lesson in Lessons)
        {
            output.WriteLine($"  {lesson.Number,2}  {lesson.Title}");
        }
    }
}
