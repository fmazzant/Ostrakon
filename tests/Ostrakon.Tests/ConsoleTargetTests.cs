using System.Globalization;
using System.Text.Json;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class ConsoleTargetTests
{
    private static async Task<string> CaptureAsync(Func<Task> action)
    {
        var original = Console.Out;
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        Console.SetOut(output);
        try
        {
            await action();
        }
        finally
        {
            Console.SetOut(original);
        }

        return output.ToString();
    }

    [Fact]
    public async Task Writes_one_readable_line_per_entry()
    {
        var target = new ConsoleTarget();

        var text = await CaptureAsync(async () => await target.WriteAsync(
            [TestData.Entry("first", category: "Cat"), TestData.Entry("second", level: LogLevel.Error, category: "Cat")],
            CancellationToken.None));

        var lines = text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith("[INF] Cat: first", lines[0]);
        Assert.EndsWith("[ERR] Cat: second", lines[1]);
    }

    [Fact]
    public async Task The_format_can_be_changed()
    {
        var target = new ConsoleTarget(new ConsoleTargetOptions { Formatter = OstrakonFormatters.JsonLines });

        var text = await CaptureAsync(async () => await target.WriteAsync([TestData.Entry("as json")], CancellationToken.None));

        Assert.Equal("as json", JsonDocument.Parse(text.Trim()).RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task ToConsole_writes_through_the_pipeline()
    {
        using var temp = new TempDirectory();

        var text = await CaptureAsync(async () =>
        {
            await using var logging = TestLogging.Create(temp, o => o.ToConsole());
            logging.CreateLogger("Console").LogWarning("Through the pipeline");
        });

        Assert.Contains("[WRN] Console: Through the pipeline", text);
    }
}
