using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Exporter;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class OpenTelemetryTargetTests
{
    private const string TraceId = "0af7651916cd43dd8448eb211c80319c";
    private const string SpanId = "b7ad6b7169203331";

    private static OpenTelemetryTarget Target(OtlpReceiver receiver, Action<OpenTelemetryTargetOptions>? configure = null)
    {
        var options = new OpenTelemetryTargetOptions
        {
            Endpoint = receiver.Endpoint,
            Protocol = receiver.Grpc ? OtlpExportProtocol.Grpc : OtlpExportProtocol.HttpProtobuf,
            ServiceName = "orders-api",
            Timeout = TimeSpan.FromSeconds(5),
        };
        configure?.Invoke(options);
        return new OpenTelemetryTarget(options);
    }

    private static async Task WriteAsync(OpenTelemetryTarget target, params LogEntry[] entries)
    {
        await target.InitializeAsync(CancellationToken.None);
        await target.WriteAsync(entries, CancellationToken.None);
        await target.DisposeAsync();
    }

    private static bool Contains(byte[] body, string text) => Contains(body, Encoding.UTF8.GetBytes(text));

    private static bool Contains(byte[] body, ReadOnlySpan<byte> bytes) => body.AsSpan().IndexOf(bytes) >= 0;

    [Theory]
    [InlineData(true, "/opentelemetry.proto.collector.logs.v1.LogsService/Export", "application/grpc")]
    [InlineData(false, "/v1/logs", "application/x-protobuf")]
    public async Task Exports_a_batch_in_one_request(bool grpc, string path, string contentType)
    {
        await using var receiver = await OtlpReceiver.StartAsync(grpc);

        await WriteAsync(
            Target(receiver),
            TestData.Entry("Order 42 created", category: "Shop.Orders", template: "Order {OrderId} created",
                properties: new Dictionary<string, object?> { ["OrderId"] = 42, ["Customer"] = "ACME" }),
            TestData.Entry("Payment failed", LogLevel.Error, exception: "System.InvalidOperationException: declined"));

        var request = Assert.Single(receiver.Requests);
        Assert.Equal(path, request.Path);
        Assert.StartsWith(contentType, request.ContentType);
        foreach (var expected in new[]
        {
            "service.name", "orders-api", "Shop.Orders", "Order 42 created", "Order {OrderId} created",
            "OrderId", "Customer", "ACME", "Payment failed", "exception.stacktrace", "declined",
        })
        {
            Assert.True(Contains(request.Body, expected), $"The export does not contain '{expected}'.");
        }
    }

    [Fact]
    public async Task Entries_keep_their_timestamp_and_trace_context()
    {
        await using var receiver = await OtlpReceiver.StartAsync(grpc: false);
        var timestamp = new DateTimeOffset(2026, 12, 5, 10, 30, 0, TimeSpan.Zero);

        await WriteAsync(Target(receiver), TestData.Entry(timestamp: timestamp, traceId: TraceId, spanId: SpanId));

        var body = receiver.SingleBody();
        var nanoseconds = (ulong)(timestamp - DateTimeOffset.UnixEpoch).Ticks * 100;
        Assert.True(Contains(body, BitConverter.GetBytes(nanoseconds)), "The export does not carry the entry's timestamp.");
        Assert.True(Contains(body, Convert.FromHexString(TraceId)), "The export does not carry the trace id.");
        Assert.True(Contains(body, Convert.FromHexString(SpanId)), "The export does not carry the span id.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_rejected_export_throws_so_the_batch_is_retried(bool grpc)
    {
        await using var receiver = await OtlpReceiver.StartAsync(grpc);
        receiver.Fail = true;
        var target = Target(receiver);
        await target.InitializeAsync(CancellationToken.None);

        await Assert.ThrowsAnyAsync<Exception>(() => target.WriteAsync([TestData.Entry()], CancellationToken.None).AsTask());

        // The same target recovers when the endpoint does.
        receiver.Fail = false;
        await target.WriteAsync([TestData.Entry("after recovery")], CancellationToken.None);
        await target.DisposeAsync();
        Assert.True(Contains(receiver.Requests.Last().Body, "after recovery"));
    }

    [Fact]
    public async Task An_unreachable_endpoint_throws()
    {
        var target = new OpenTelemetryTarget(new OpenTelemetryTargetOptions
        {
            Endpoint = new Uri("http://127.0.0.1:9/v1/logs"),
            Timeout = TimeSpan.FromSeconds(2),
        });
        await target.InitializeAsync(CancellationToken.None);

        await Assert.ThrowsAnyAsync<Exception>(() => target.WriteAsync([TestData.Entry()], CancellationToken.None).AsTask());
        await target.DisposeAsync();
    }

    [Theory]
    [InlineData("http://collector:4317", OtlpExportProtocol.Grpc, "http://collector:4317/")]
    [InlineData("http://collector:4318", OtlpExportProtocol.HttpProtobuf, "http://collector:4318/v1/logs")]
    [InlineData("https://otlp.example.com/v1/logs", OtlpExportProtocol.HttpProtobuf, "https://otlp.example.com/v1/logs")]
    [InlineData("https://otlp.example.com", OtlpExportProtocol.Grpc, "https://otlp.example.com/")]
    public void The_protocol_follows_the_endpoint(string endpoint, OtlpExportProtocol protocol, string used)
    {
        var target = new OpenTelemetryTarget(new OpenTelemetryTargetOptions { Endpoint = new Uri(endpoint) });

        Assert.Equal(protocol, target.Protocol);
        Assert.Equal(used, target.Endpoint.ToString());
    }

    [Fact]
    public void An_explicit_protocol_wins_and_gets_the_signal_path()
    {
        var target = new OpenTelemetryTarget(new OpenTelemetryTargetOptions
        {
            Endpoint = new Uri("http://collector:4317"),
            Protocol = OtlpExportProtocol.HttpProtobuf,
        });

        Assert.Equal("http://collector:4317/v1/logs", target.Endpoint.ToString());
    }

    [Fact]
    public void An_endpoint_given_in_code_must_be_an_absolute_url()
        => Assert.Throws<ArgumentException>(() => new OstrakonBuilder(new ServiceCollection()).ToOpenTelemetry("collector"));

    private static OpenTelemetryTarget FromEnvironment(Dictionary<string, string> variables, OpenTelemetryTargetOptions? options = null)
        => new(options, applicationName: "App", name => variables.GetValueOrDefault(name));

    [Fact]
    public void Without_endpoint_nor_environment_the_OTLP_default_is_used()
    {
        var target = FromEnvironment([]);

        Assert.Equal("http://localhost:4317/", target.Endpoint.ToString());
        Assert.Equal(OtlpExportProtocol.Grpc, target.Protocol);
        Assert.Equal("App", target.ServiceName);
    }

    [Fact]
    public void The_Aspire_environment_variables_are_used()
    {
        // What the Aspire AppHost sets for a project.
        var target = FromEnvironment(new()
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "https://localhost:21011",
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "grpc",
            ["OTEL_EXPORTER_OTLP_HEADERS"] = "x-otlp-api-key=secret",
            ["OTEL_SERVICE_NAME"] = "orders-api",
        });

        Assert.Equal("https://localhost:21011/", target.Endpoint.ToString());
        Assert.Equal(OtlpExportProtocol.Grpc, target.Protocol);
        Assert.Equal("orders-api", target.ServiceName);
    }

    [Theory]
    [InlineData("http://collector:4318", "http://collector:4318/v1/logs")]
    [InlineData("http://collector:4318/otlp/", "http://collector:4318/otlp/v1/logs")]
    public void Over_http_the_base_endpoint_gets_the_logs_path(string variable, string used)
    {
        var target = FromEnvironment(new()
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = variable,
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf",
        });

        Assert.Equal(used, target.Endpoint.ToString());
    }

    [Fact]
    public void The_logs_variables_win_over_the_generic_ones_and_code_wins_over_both()
    {
        var variables = new Dictionary<string, string>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://generic:4317",
            ["OTEL_EXPORTER_OTLP_LOGS_ENDPOINT"] = "http://logs:4318/custom/logs",
            ["OTEL_EXPORTER_OTLP_LOGS_PROTOCOL"] = "http/protobuf",
            ["OTEL_SERVICE_NAME"] = "from-environment",
        };

        var fromVariables = FromEnvironment(variables);
        Assert.Equal("http://logs:4318/custom/logs", fromVariables.Endpoint.ToString());
        Assert.Equal(OtlpExportProtocol.HttpProtobuf, fromVariables.Protocol);

        var fromCode = FromEnvironment(variables, new() { Endpoint = new Uri("http://code:4317"), Protocol = OtlpExportProtocol.Grpc, ServiceName = "from-code" });
        Assert.Equal("http://code:4317/", fromCode.Endpoint.ToString());
        Assert.Equal("from-code", fromCode.ServiceName);
    }

    [Fact]
    public void The_true_value_of_the_key_uses_the_environment()
    {
        var section = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ostrakon:OpenTelemetry"] = "true" })
            .Build()
            .GetSection("Ostrakon");
        var builder = new OstrakonBuilder(new ServiceCollection());

        OstrakonConfiguration.Apply(builder, section);

        Assert.Single(builder.Targets);
    }

    [Fact]
    public async Task ToOpenTelemetry_exports_through_the_pipeline_with_the_trace_of_the_caller()
    {
        using var temp = new TempDirectory();
        await using var receiver = await OtlpReceiver.StartAsync(grpc: true);

        await using (var logging = TestLogging.Create(temp, o => o.ToOpenTelemetry(receiver.Endpoint.ToString())))
        {
            using var activity = new Activity("checkout").SetIdFormat(ActivityIdFormat.W3C).Start();
            logging.CreateLogger("Shop.Checkout").LogInformation("Checkout {CartId} started", 7);
            await logging.FlushAsync();

            var body = Assert.Single(receiver.Requests).Body;
            Assert.True(Contains(body, "Checkout 7 started"));
            Assert.True(Contains(body, activity.TraceId.ToHexString() is var id ? Convert.FromHexString(id) : []));
        }
    }

    [Fact]
    public async Task The_OpenTelemetry_key_turns_the_target_on_from_configuration()
    {
        using var temp = new TempDirectory();
        await using var receiver = await OtlpReceiver.StartAsync(grpc: false);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Ostrakon:OpenTelemetry"] = new Uri(receiver.Endpoint, "/v1/logs").ToString(),
            })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment("ConfiguredApp", "Test"))
            .AddLogging(b =>
            {
                b.SetMinimumLevel(LogLevel.Trace);
                b.AddConfiguration(configuration.GetSection("Logging"));
                b.AddOstrakon();
                b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
            });

        await using (var provider = services.BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<OpenTelemetryTargetTests>>().LogWarning("From configuration");
        }

        var body = Assert.Single(receiver.Requests).Body;
        Assert.True(Contains(body, "From configuration"));
        Assert.True(Contains(body, "ConfiguredApp"), "The service name defaults to the application name.");
    }
}
