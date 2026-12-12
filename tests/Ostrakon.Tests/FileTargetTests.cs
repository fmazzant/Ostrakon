using System.Text.Json;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class FileTargetTests
{
    private static readonly DateTimeOffset Day1 = TestData.LocalNoon(2026, 12, 5);
    private static readonly DateTimeOffset Day2 = TestData.LocalNoon(2026, 12, 6);

    private static async Task WriteAsync(FileTarget target, params LogEntry[] entries)
    {
        await target.InitializeAsync(CancellationToken.None);
        await target.WriteAsync(entries, CancellationToken.None);
        await target.DisposeAsync();
    }

    [Fact]
    public async Task Writes_one_json_object_per_line_in_a_daily_file()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app" });

        await WriteAsync(target, TestData.Entry("first", timestamp: Day1), TestData.Entry("second", timestamp: Day1));

        Assert.Equal(["app-20261205.jsonl"], temp.Files());
        var lines = File.ReadAllLines(temp.Combine("app-20261205.jsonl"));
        Assert.Equal(["first", "second"], lines.Select(l => JsonDocument.Parse(l).RootElement.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task Files_have_no_byte_order_mark()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app" });

        await WriteAsync(target, TestData.Entry("è", timestamp: Day1));

        var bytes = await File.ReadAllBytesAsync(temp.Combine("app-20261205.jsonl"));
        Assert.Equal((byte)'{', bytes[0]);
    }

    [Fact]
    public async Task Plain_text_files_use_the_log_extension()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", Formatter = OstrakonFormatters.PlainText });

        await WriteAsync(target, TestData.Entry("readable", timestamp: Day1));

        Assert.Equal(["app-20261205.log"], temp.Files());
        Assert.EndsWith(": readable", File.ReadAllLines(temp.Combine("app-20261205.log")).Single());
    }

    [Fact]
    public async Task Indented_json_files_use_the_json_extension_and_keep_every_entry()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", Formatter = OstrakonFormatters.JsonIndented });

        await WriteAsync(target, TestData.Entry("first", timestamp: Day1), TestData.Entry("second", timestamp: Day1));

        Assert.Equal(["app-20261205.json"], temp.Files());
        var text = await File.ReadAllTextAsync(temp.Combine("app-20261205.json"));
        var objects = text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["first", "second"], objects.Select(o => JsonDocument.Parse(o).RootElement.GetProperty("message").GetString()));
        Assert.EndsWith("}\n\n", text);
    }

    [Theory]
    [InlineData("txt")]
    [InlineData(".txt")]
    public async Task The_extension_can_be_chosen(string extension)
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", FileExtension = extension });

        await WriteAsync(target, TestData.Entry(timestamp: Day1));

        Assert.Equal(["app-20261205.txt"], temp.Files());
    }

    [Fact]
    public async Task A_new_day_starts_a_new_file_and_late_entries_stay_in_the_current_one()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", RetainDays = 0 });

        await WriteAsync(
            target,
            TestData.Entry("day 1", timestamp: Day1),
            TestData.Entry("day 2", timestamp: Day2),
            TestData.Entry("late day 1", timestamp: Day1));

        Assert.Equal(["app-20261205.jsonl", "app-20261206.jsonl"], temp.Files());
        Assert.Single(File.ReadAllLines(temp.Combine("app-20261205.jsonl")));
        Assert.Equal(2, File.ReadAllLines(temp.Combine("app-20261206.jsonl")).Length);
    }

    [Fact]
    public async Task Rolls_to_a_new_file_at_the_size_limit()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", MaxFileSizeBytes = 400 });
        var entries = Enumerable.Range(0, 10).Select(i => TestData.Entry($"entry {i} {new string('x', 60)}", timestamp: Day1)).ToArray();

        await WriteAsync(target, entries);

        var files = temp.Files();
        Assert.True(files.Length > 1);
        Assert.Equal("app-20261205.jsonl", files[0]);
        Assert.Equal("app-20261205_001.jsonl", files[1]);
        Assert.All(files, f => Assert.True(new FileInfo(temp.Combine(f)).Length <= 400));
        Assert.Equal(10, files.Sum(f => File.ReadAllLines(temp.Combine(f)).Length));
    }

    [Fact]
    public async Task An_entry_larger_than_the_limit_is_still_written()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", MaxFileSizeBytes = 50 });

        await WriteAsync(target, TestData.Entry(new string('x', 200), timestamp: Day1));

        Assert.Single(File.ReadAllLines(temp.Combine(Assert.Single(temp.Files()))));
    }

    [Fact]
    public async Task After_a_restart_appends_to_the_file_of_the_day()
    {
        using var temp = new TempDirectory();
        var options = new FileTargetOptions { Path = temp.Path, FileName = "app" };

        await WriteAsync(new FileTarget(options), TestData.Entry("before restart", timestamp: Day1));
        await WriteAsync(new FileTarget(options), TestData.Entry("after restart", timestamp: Day1));

        Assert.Equal(2, File.ReadAllLines(temp.Combine(Assert.Single(temp.Files()))).Length);
    }

    [Fact]
    public async Task After_a_restart_skips_files_that_are_already_full()
    {
        using var temp = new TempDirectory();
        await File.WriteAllTextAsync(temp.Combine("app-20261205.jsonl"), new string('x', 500));
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", MaxFileSizeBytes = 500 });

        await WriteAsync(target, TestData.Entry("new", timestamp: Day1));

        Assert.Equal(["app-20261205.jsonl", "app-20261205_001.jsonl"], temp.Files());
        Assert.Contains("new", File.ReadAllText(temp.Combine("app-20261205_001.jsonl")));
    }

    [Fact]
    public async Task Deletes_only_its_own_files_older_than_the_retention()
    {
        using var temp = new TempDirectory();
        var old = DateTime.Now.AddDays(-10);
        foreach (var name in new[] { "app-20200101.jsonl", "other-20200101.jsonl", "app-20200101.log" })
        {
            await File.WriteAllTextAsync(temp.Combine(name), "{}");
            File.SetLastWriteTime(temp.Combine(name), old);
        }

        await File.WriteAllTextAsync(temp.Combine("app-recent.jsonl"), "{}");

        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", RetainDays = 7 });
        await target.InitializeAsync(CancellationToken.None);
        await target.DisposeAsync();

        Assert.Equal(["app-20200101.log", "app-recent.jsonl", "other-20200101.jsonl"], temp.Files());
    }

    [Fact]
    public async Task Retention_keeps_the_files_of_a_target_whose_name_starts_with_the_same_prefix()
    {
        using var temp = new TempDirectory();
        var old = DateTime.Now.AddDays(-10);
        string[] names =
        [
            // Written by this target "app": expired, deleted.
            "app-20200101.jsonl", "app-20200101_002.jsonl", "app-20200101-error.jsonl", "app-20200101-info_001.jsonl",
            // Written by the target "app-audit", or by someone else: kept.
            "app-audit-20200101.jsonl", "app-audit-20200101_001.jsonl", "app-audit-20200101-error.jsonl", "app-notes.jsonl",
        ];
        foreach (var name in names)
        {
            await File.WriteAllTextAsync(temp.Combine(name), "{}");
            File.SetLastWriteTime(temp.Combine(name), old);
        }

        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", RetainDays = 7 });
        await target.InitializeAsync(CancellationToken.None);
        await target.DisposeAsync();

        Assert.Equal(
            ["app-audit-20200101-error.jsonl", "app-audit-20200101.jsonl", "app-audit-20200101_001.jsonl", "app-notes.jsonl"],
            temp.Files());
    }

    [Theory]
    [InlineData("app-20261205.log", true)]
    [InlineData("APP-20261205.LOG", true)]
    [InlineData("app-20261205_001.log", true)]
    [InlineData("app-20261205_1000.log", true)]
    [InlineData("app-20261205-error.log", true)]
    [InlineData("app-20261205-warning_012.log", true)]
    [InlineData("app-20261205-info.log", true)]
    [InlineData("app-audit-20261205.log", false)]
    [InlineData("app-2026120.log", false)]
    [InlineData("app-20261205-debug.log", false)]
    [InlineData("app-20261205_01.log", false)]
    [InlineData("app-20261205.log.bak", false)]
    [InlineData("app-20261205.jsonl", false)]
    [InlineData("app.v2-20261205.log", false)]
    public void Own_file_names_are_recognized(string name, bool own)
    {
        Assert.Equal(own, FileTarget.OwnFileName("app", ".log").IsMatch(name));
    }

    [Fact]
    public async Task Files_can_be_read_while_the_target_writes()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app" });
        await target.InitializeAsync(CancellationToken.None);
        await target.WriteAsync([TestData.Entry("visible", timestamp: Day1)], CancellationToken.None);

        using (var reader = new StreamReader(new FileStream(
            temp.Combine("app-20261205.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
        {
            Assert.Contains("visible", await reader.ReadToEndAsync());
        }

        await target.DisposeAsync();
    }

    [Fact]
    public async Task SplitByLevel_writes_error_warning_and_info_files()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", SplitByLevel = true });

        await WriteAsync(
            target,
            TestData.Entry("trace", LogLevel.Trace, timestamp: Day1),
            TestData.Entry("debug", LogLevel.Debug, timestamp: Day1),
            TestData.Entry("information", LogLevel.Information, timestamp: Day1),
            TestData.Entry("warning", LogLevel.Warning, timestamp: Day1),
            TestData.Entry("error", LogLevel.Error, timestamp: Day1),
            TestData.Entry("critical", LogLevel.Critical, timestamp: Day1));

        Assert.Equal(["app-20261205-error.jsonl", "app-20261205-info.jsonl", "app-20261205-warning.jsonl"], temp.Files());
        Assert.Equal(["error", "critical"], Messages("app-20261205-error.jsonl"));
        Assert.Equal(["warning"], Messages("app-20261205-warning.jsonl"));
        Assert.Equal(["trace", "debug", "information"], Messages("app-20261205-info.jsonl"));

        IEnumerable<string?> Messages(string file) => File.ReadAllLines(temp.Combine(file))
            .Select(l => JsonDocument.Parse(l).RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task SplitByLevel_creates_only_the_files_of_the_levels_logged()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", SplitByLevel = true });

        await WriteAsync(target, TestData.Entry("only info", timestamp: Day1));

        Assert.Equal(["app-20261205-info.jsonl"], temp.Files());
    }

    [Fact]
    public async Task SplitByLevel_rolls_each_file_on_its_own()
    {
        using var temp = new TempDirectory();
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", SplitByLevel = true, MaxFileSizeBytes = 400 });
        var infos = Enumerable.Range(0, 10).Select(i => TestData.Entry($"info {i} {new string('x', 60)}", timestamp: Day1));

        await WriteAsync(target, [.. infos, TestData.Entry("one error", LogLevel.Error, timestamp: Day1)]);

        var files = temp.Files();
        Assert.Contains("app-20261205-info_001.jsonl", files);
        Assert.Single(files, f => f.Contains("-error"));
        Assert.Single(File.ReadAllLines(temp.Combine("app-20261205-error.jsonl")));
    }

    [Fact]
    public async Task A_file_emptied_by_another_process_gets_no_NUL_bytes()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("app-20261205.log");
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app", Formatter = OstrakonFormatters.PlainText });
        await target.InitializeAsync(CancellationToken.None);
        await target.WriteAsync([TestData.Entry($"before {new string('x', 500)}", timestamp: Day1)], CancellationToken.None);

        // What an editor does when the user clears the file and saves it.
        using (var editor = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            editor.SetLength(0);
        }

        await target.WriteAsync([TestData.Entry("after", timestamp: Day1)], CancellationToken.None);
        await target.DisposeAsync();

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.DoesNotContain((byte)0, bytes);
        Assert.EndsWith(": after", File.ReadAllLines(path).Single());
    }

    [Fact]
    public async Task A_file_deleted_by_another_process_is_created_again()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("app-20261205.jsonl");
        var target = new FileTarget(new FileTargetOptions { Path = temp.Path, FileName = "app" });
        await target.InitializeAsync(CancellationToken.None);
        await target.WriteAsync([TestData.Entry("before", timestamp: Day1)], CancellationToken.None);

        File.Delete(path);
        if (File.Exists(path))
        {
            // Older Windows (before 10 1903 / Server 2022) keeps the name of a deleted file while a handle
            // is open, so there is nothing to recreate until the target closes it.
            await target.DisposeAsync();
            return;
        }

        await target.WriteAsync([TestData.Entry("after", timestamp: Day1)], CancellationToken.None);
        await target.DisposeAsync();

        var line = Assert.Single(File.ReadAllLines(path));
        Assert.Equal("after", JsonDocument.Parse(line).RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public void Relative_paths_are_resolved_against_the_application_folder()
    {
        var target = new FileTarget(new FileTargetOptions { Path = "logs" });

        Assert.Equal(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "logs")), target.Directory);
    }

    [Fact]
    public async Task ToFile_writes_through_the_pipeline()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("files");

        await using (var logging = TestLogging.Create(temp, o => o.ToFile(f =>
        {
            f.Path = folder;
            f.FileName = "pipeline";
        })))
        {
            logging.CreateLogger().LogInformation("Through the pipeline");
        }

        var file = Assert.Single(Directory.GetFiles(folder, "pipeline-*.jsonl"));
        Assert.Contains("Through the pipeline", await File.ReadAllTextAsync(file));
    }
}
