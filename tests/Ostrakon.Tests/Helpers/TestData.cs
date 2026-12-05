using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Ostrakon.Tests.Helpers;

internal static class TestData
{
    public static LogEntry Entry(
        string message = "Hello",
        LogLevel level = LogLevel.Information,
        DateTimeOffset? timestamp = null,
        IReadOnlyDictionary<string, object?>? properties = null,
        string? exception = null,
        string category = "Tests.Category",
        string? template = null,
        EventId eventId = default,
        string? traceId = null,
        string? spanId = null)
        => new(
            timestamp ?? DateTimeOffset.UtcNow,
            level,
            category,
            eventId,
            message,
            template,
            properties ?? new Dictionary<string, object?>(),
            exception,
            traceId,
            spanId);

    /// <summary>Noon of <paramref name="day"/> in local time, so that the local date is unambiguous.</summary>
    public static DateTimeOffset LocalNoon(int year, int month, int day)
        => new(new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Local));

    public static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the condition.");
            await Task.Delay(10);
        }
    }
}

internal sealed class FakeHostEnvironment(string applicationName, string environmentName) : IHostEnvironment
{
    public string ApplicationName { get; set; } = applicationName;

    public string EnvironmentName { get; set; } = environmentName;

    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
