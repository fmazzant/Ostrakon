using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class HttpTargetTests
{
    private static HttpTarget Target(HttpReceiver receiver, Action<HttpTargetOptions>? configure = null)
    {
        var options = new HttpTargetOptions { Url = receiver.Url, Timeout = TimeSpan.FromSeconds(5) };
        configure?.Invoke(options);
        return new HttpTarget(options);
    }

    private static async Task WriteAsync(HttpTarget target, params LogEntry[] entries)
    {
        await target.InitializeAsync(CancellationToken.None);
        await target.WriteAsync(entries, CancellationToken.None);
        await target.DisposeAsync();
    }

    [Fact]
    public async Task Posts_a_batch_as_one_gzip_compressed_json_array()
    {
        await using var receiver = await HttpReceiver.StartAsync();
        var timestamp = new DateTimeOffset(2026, 12, 5, 10, 30, 0, TimeSpan.Zero);

        await WriteAsync(
            Target(receiver),
            TestData.Entry("Order 42 created", timestamp: timestamp, category: "Shop.Orders", template: "Order {OrderId} created",
                properties: new Dictionary<string, object?> { ["OrderId"] = 42, ["Customer"] = "Anna" },
                eventId: new EventId(7, "OrderCreated"), traceId: "0af7651916cd43dd8448eb211c80319c", spanId: "b7ad6b7169203331"),
            TestData.Entry("Payment failed", LogLevel.Error, exception: "System.InvalidOperationException: declined"));

        var request = receiver.Single();
        Assert.Equal("POST", request.Method);
        Assert.Equal("/ingest", request.Path);
        Assert.Equal("application/json; charset=utf-8", request.ContentType);
        Assert.True(request.Compressed);

        var entries = request.Entries();
        Assert.Equal(2, entries.Length);
        var first = entries[0];
        Assert.Equal(timestamp, first.GetProperty("timestamp").GetDateTimeOffset());
        Assert.Equal("Information", first.GetProperty("level").GetString());
        Assert.Equal("Shop.Orders", first.GetProperty("category").GetString());
        Assert.Equal(7, first.GetProperty("eventId").GetInt32());
        Assert.Equal("OrderCreated", first.GetProperty("eventName").GetString());
        Assert.Equal("Order 42 created", first.GetProperty("message").GetString());
        Assert.Equal("Order {OrderId} created", first.GetProperty("template").GetString());
        Assert.Equal(42, first.GetProperty("properties").GetProperty("OrderId").GetInt32());
        Assert.Equal("Anna", first.GetProperty("properties").GetProperty("Customer").GetString());
        Assert.Equal("0af7651916cd43dd8448eb211c80319c", first.GetProperty("traceId").GetString());
        Assert.Equal("b7ad6b7169203331", first.GetProperty("spanId").GetString());
        Assert.Equal("Error", entries[1].GetProperty("level").GetString());
        Assert.Equal("System.InvalidOperationException: declined", entries[1].GetProperty("exception").GetString());
    }

    [Fact]
    public async Task Sends_the_headers_and_can_send_the_body_uncompressed()
    {
        await using var receiver = await HttpReceiver.StartAsync();

        await WriteAsync(
            Target(receiver, h =>
            {
                h.Compress = false;
                h.Headers["Authorization"] = "Bearer secret";
                h.Headers["X-Api-Key"] = "key-1";
                h.Headers["Content-Language"] = "it";
            }),
            TestData.Entry("Città"));

        var request = receiver.Single();
        Assert.False(request.Compressed);
        Assert.Equal("Bearer secret", request.Headers["Authorization"]);
        Assert.Equal("key-1", request.Headers["X-Api-Key"]);
        Assert.Equal("it", request.Headers["Content-Language"]);
        Assert.StartsWith("[{", Encoding.UTF8.GetString(request.Body));
        Assert.Equal("Città", Assert.Single(request.Entries()).GetProperty("message").GetString());
    }

    [Fact]
    public async Task An_empty_batch_sends_nothing()
    {
        await using var receiver = await HttpReceiver.StartAsync();

        await WriteAsync(Target(receiver));

        Assert.Empty(receiver.Requests);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(503)]
    public async Task A_response_other_than_2xx_throws_so_the_batch_is_retried(int status)
    {
        await using var receiver = await HttpReceiver.StartAsync();
        receiver.StatusCode = status;
        var target = Target(receiver);
        await target.InitializeAsync(CancellationToken.None);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => target.WriteAsync([TestData.Entry()], CancellationToken.None).AsTask());
        Assert.Equal((HttpStatusCode)status, ex.StatusCode);
        Assert.Contains(status.ToString(System.Globalization.CultureInfo.InvariantCulture), ex.Message);

        // The same target recovers when the endpoint does.
        receiver.StatusCode = null;
        await target.WriteAsync([TestData.Entry("after recovery")], CancellationToken.None);
        await target.DisposeAsync();
        Assert.Equal("after recovery", receiver.Requests.Last().Entries()[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task An_unreachable_endpoint_throws()
    {
        var target = new HttpTarget(new HttpTargetOptions { Url = new Uri("http://127.0.0.1:9/ingest"), Timeout = TimeSpan.FromSeconds(2) });
        await target.InitializeAsync(CancellationToken.None);

        await Assert.ThrowsAnyAsync<Exception>(() => target.WriteAsync([TestData.Entry()], CancellationToken.None).AsTask());
        await target.DisposeAsync();
    }

    [Theory]
    [InlineData("logs.example.com/ingest")]
    [InlineData("ftp://logs.example.com/ingest")]
    [InlineData("/ingest")]
    public void The_url_must_be_an_absolute_http_url(string url)
        => Assert.Throws<ArgumentException>(() => new OstrakonBuilder(new ServiceCollection()).ToHttp(url));

    [Fact]
    public void The_url_is_required()
        => Assert.Throws<ArgumentException>(() => new HttpTarget(new HttpTargetOptions()));

    [Fact]
    public async Task ToHttp_sends_through_the_pipeline_with_the_trace_of_the_caller()
    {
        using var temp = new TempDirectory();
        await using var receiver = await HttpReceiver.StartAsync();

        await using (var logging = TestLogging.Create(temp, o => o.ToHttp(receiver.Url.ToString(), minLevel: LogLevel.Information)))
        {
            using var activity = new Activity("checkout").SetIdFormat(ActivityIdFormat.W3C).Start();
            var logger = logging.CreateLogger("Shop.Checkout");
            logger.LogDebug("Not sent: below the minLevel of the target");
            logger.LogInformation("Checkout {CartId} started", 7);
            await logging.FlushAsync();

            var entry = Assert.Single(receiver.Single().Entries());
            Assert.Equal("Checkout 7 started", entry.GetProperty("message").GetString());
            Assert.Equal(activity.TraceId.ToHexString(), entry.GetProperty("traceId").GetString());
        }
    }

    [Fact]
    public async Task A_failing_endpoint_gets_the_retries_and_the_fallback_file()
    {
        using var temp = new TempDirectory();
        await using var receiver = await HttpReceiver.StartAsync();
        receiver.StatusCode = 500;

        await using (var logging = TestLogging.Create(temp, o => o
            .Configure(x => x.RetryAttempts = 2)
            .ToHttp(receiver.Url.ToString())))
        {
            logging.CreateLogger().LogError("Payment failed");
            await logging.FlushAsync();
        }

        Assert.Equal(3, receiver.Requests.Count);
        var fallback = Assert.Single(Directory.GetFiles(temp.Fallback, "HttpTarget-*.jsonl"));
        Assert.Contains("Payment failed", File.ReadAllText(fallback));
    }

    [Fact]
    public async Task The_Http_key_turns_the_target_on_from_configuration()
    {
        using var temp = new TempDirectory();
        await using var receiver = await HttpReceiver.StartAsync();

        await LogFromConfigurationAsync(temp, new() { ["Logging:Ostrakon:Http"] = receiver.Url.ToString() }, "From configuration");

        Assert.Equal("From configuration", receiver.Single().Entries()[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task The_object_form_of_the_Http_key_takes_the_settings()
    {
        using var temp = new TempDirectory();
        await using var receiver = await HttpReceiver.StartAsync();

        await LogFromConfigurationAsync(temp, new()
        {
            ["Logging:Ostrakon:Http:Url"] = receiver.Url.ToString(),
            ["Logging:Ostrakon:Http:Headers:X-Api-Key"] = "key-1",
            ["Logging:Ostrakon:Http:Compress"] = "false",
            ["Logging:Ostrakon:Http:Timeout"] = "00:00:30",
        }, "With settings");

        var request = receiver.Single();
        Assert.Equal("key-1", request.Headers["X-Api-Key"]);
        Assert.False(request.Compressed);
    }

    [Theory]
    [InlineData("Logging:Ostrakon:Http:Compress", "maybe")]
    [InlineData("Logging:Ostrakon:Http:Retries", "3")]
    public async Task A_wrong_setting_of_the_Http_key_is_reported_and_the_target_skipped(string key, string value)
    {
        using var temp = new TempDirectory();
        await using var receiver = await HttpReceiver.StartAsync();

        await LogFromConfigurationAsync(temp, new() { ["Logging:Ostrakon:Http:Url"] = receiver.Url.ToString(), [key] = value }, "Not sent");

        Assert.Empty(receiver.Requests);
        var selfLog = File.ReadAllText(Assert.Single(Directory.GetFiles(temp.Fallback, "ostrakon-selflog-*.txt")));
        Assert.Contains("'Logging:Ostrakon:Http' could not be applied", selfLog);
        Assert.Contains(value, selfLog);
    }

    [Fact]
    public void The_true_value_is_not_a_url()
    {
        var section = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ostrakon:Http"] = "true" })
            .Build()
            .GetSection("Ostrakon:Http");

        Assert.Throws<ArgumentException>(() => HttpBuilderExtensions.Apply(new OstrakonBuilder(new ServiceCollection()), section));
    }

    private static async Task LogFromConfigurationAsync(TempDirectory temp, Dictionary<string, string?> values, string message)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection().AddLogging(b =>
        {
            b.SetMinimumLevel(LogLevel.Trace);
            b.AddConfiguration(configuration.GetSection("Logging"));
            b.AddOstrakon();
            b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
        });

        await using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ILogger<HttpTargetTests>>().LogWarning(message);
    }
}
