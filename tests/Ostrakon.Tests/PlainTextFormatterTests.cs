using System.Globalization;
using System.Text.RegularExpressions;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class PlainTextFormatterTests
{
    private static string Format(LogEntry entry)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        OstrakonFormatters.PlainText.Format(entry, writer);
        return writer.ToString();
    }

    [Fact]
    public void Writes_local_time_level_category_and_message_on_one_line()
    {
        var text = Format(TestData.Entry(message: "Order created", category: "MyApp.Orders", timestamp: TestData.LocalNoon(2026, 12, 5)));

        Assert.Matches(
            new Regex(@"^2026-12-05 12:00:00\.000 [+-]\d{2}:\d{2} \[INF\] MyApp\.Orders: Order created$"),
            text);
    }

    [Theory]
    [InlineData(LogLevel.Trace, "TRC")]
    [InlineData(LogLevel.Debug, "DBG")]
    [InlineData(LogLevel.Information, "INF")]
    [InlineData(LogLevel.Warning, "WRN")]
    [InlineData(LogLevel.Error, "ERR")]
    [InlineData(LogLevel.Critical, "CRT")]
    public void Uses_three_letter_levels(LogLevel level, string code)
        => Assert.Contains($" [{code}] ", Format(TestData.Entry(level: level)));

    [Fact]
    public void Writes_the_exception_on_the_following_lines()
    {
        var text = Format(TestData.Entry(message: "Failed", exception: "System.Exception: boom"));

        Assert.EndsWith(": Failed" + Environment.NewLine + "System.Exception: boom", text);
    }
}
