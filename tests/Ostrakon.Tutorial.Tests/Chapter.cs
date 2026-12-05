using System.Text.RegularExpressions;

namespace Ostrakon.Tutorial.Tests;

/// <summary>Reads the chapters of docs/tutorial, from the repository the tests run in.</summary>
internal static partial class Chapter
{
    private static readonly string s_folder = Path.Combine(RepositoryRoot(), "docs", "tutorial");

    /// <summary>The numbers of the chapters, from their file names: <c>01-a-first-log.md</c> is 1.</summary>
    public static int[] Numbers()
        => Directory.EnumerateFiles(s_folder, "*.md")
            .Select(Path.GetFileName)
            .Select(name => FileNumber().Match(name!))
            .Where(match => match.Success)
            .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            .Order()
            .ToArray();

    /// <summary>The first <c>text</c> block after the heading "Run it" of a chapter: the output of its lesson.</summary>
    public static string RunItOutput(int number)
    {
        var file = Assert.Single(Directory.GetFiles(s_folder, $"{number:00}-*.md"));
        var lines = File.ReadAllLines(file);

        var heading = Array.FindIndex(lines, l => l.TrimEnd() == "## Run it");
        Assert.True(heading >= 0, $"{Path.GetFileName(file)} has no \"## Run it\" heading.");

        var start = Array.FindIndex(lines, heading, l => l.TrimEnd() == "```text");
        Assert.True(start >= 0, $"{Path.GetFileName(file)} has no ```text block after \"## Run it\".");

        var end = Array.FindIndex(lines, start + 1, l => l.TrimEnd() == "```");
        Assert.True(end > start, $"The ```text block of {Path.GetFileName(file)} is not closed.");

        return string.Join('\n', lines[(start + 1)..end]);
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Ostrakon.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Ostrakon.slnx not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"^(\d{2})-.+\.md$")]
    private static partial Regex FileNumber();
}
