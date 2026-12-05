using Mafesoft.Logging.Ostrakon.Tutorial;
using Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

// The self-log folder and the OTEL_* variables of chapter 11 are process-wide: one lesson at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Ostrakon.Tutorial.Tests;

/// <summary>
/// Each lesson must print exactly the output shown in its chapter of docs/tutorial, the first <c>text</c> block
/// after the heading "Run it", so the tutorial cannot drift away from the code.
/// </summary>
public class LessonOutputTests
{
    public static TheoryData<int> Numbers()
    {
        var numbers = new TheoryData<int>();
        foreach (var lesson in TutorialRunner.Lessons)
        {
            numbers.Add(lesson.Number);
        }

        return numbers;
    }

    [Theory]
    [MemberData(nameof(Numbers))]
    public async Task The_lesson_prints_what_its_chapter_shows(int number)
    {
        var lesson = TutorialRunner.Lessons.Single(l => l.Number == number);
        var expected = Chapter.RunItOutput(number);

        using var output = new StringWriter();
        await lesson.RunAsync(output, CancellationToken.None);

        Assert.Equal(Normalize(expected), Normalize(output.ToString()));
    }

    [Fact]
    public void Every_chapter_has_its_lesson_and_every_lesson_its_chapter()
    {
        var chapters = Chapter.Numbers();
        var lessons = TutorialRunner.Lessons.Select(l => l.Number).ToArray();

        Assert.Equal(chapters, lessons);
        Assert.Equal(Enumerable.Range(1, lessons.Length), lessons);
    }

    [Fact]
    public async Task The_runner_lists_the_lessons_without_arguments()
    {
        using var output = new StringWriter();

        var exitCode = await TutorialRunner.RunAsync([], output);

        Assert.Equal(0, exitCode);
        foreach (ILesson lesson in TutorialRunner.Lessons)
        {
            Assert.Contains(lesson.Title, output.ToString());
        }
    }

    [Fact]
    public async Task The_runner_refuses_an_unknown_lesson()
    {
        using var output = new StringWriter();

        Assert.Equal(1, await TutorialRunner.RunAsync(["99"], output));
        Assert.StartsWith("Unknown lesson '99'.", output.ToString());
    }

    private static string Normalize(string text)
        => string.Join('\n', text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd())).Trim();
}
