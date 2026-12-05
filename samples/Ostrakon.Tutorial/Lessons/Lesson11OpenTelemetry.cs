using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 11: the OpenTelemetry target: an export over OTLP, one request per batch; the endpoint and the service
/// from the OTEL_* variables, as .NET Aspire sets them; a collector that does not answer.
/// </summary>
public sealed class Lesson11OpenTelemetry : ILesson
{
    public int Number => 11;

    public string Title => "OpenTelemetry and .NET Aspire";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();

        // 1. A small OTLP receiver over HTTP/protobuf on a free port, standing for a collector or the Aspire dashboard.
        await using var collector = await Collector.StartAsync();
        output.WriteLine("A collector listens on http://127.0.0.1:<port>");

        // 2. The endpoint given in code. Its path, /v1/logs, says HTTP/protobuf.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x => x.FallbackPath = folder.Fallback)
            .ToOpenTelemetry(collector.Endpoint + "v1/logs", t => t.ServiceName = "shop"))))
        {
            var logger = logging.CreateLogger("Shop.Orders");
            logger.LogInformation("Order {OrderId} created for {Customer}", 42, "Anna");
            logger.LogWarning("Stock of {Product} is low", "pens");
            await logging.FlushAsync();
        }

        output.WriteLine("ToOpenTelemetry(endpoint):");
        collector.Print(output, "shop", "Order 42 created for Anna", "Stock of pens is low");

        // 3. No endpoint in code: the standard variables, the ones an Aspire AppHost gives each of its projects.
        var variables = new Dictionary<string, string>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = collector.Endpoint,
            ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf",
            ["OTEL_SERVICE_NAME"] = "shop-api",
        };
        foreach (var (name, value) in variables)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        try
        {
            await using var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
                .Configure(x => x.FallbackPath = folder.Fallback)
                .ToOpenTelemetry()));
            logging.CreateLogger("Shop.Orders").LogInformation("Order {OrderId} created for {Customer}", 43, "Ben");
            await logging.FlushAsync();
        }
        finally
        {
            foreach (var name in variables.Keys)
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }

        output.WriteLine("ToOpenTelemetry(), from the OTEL_* variables:");
        collector.Print(output, "shop-api", "Order 43 created for Ben");

        // 4. The collector refuses the exports: the batch is retried, then saved in the fallback file.
        collector.Fail = true;
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x =>
            {
                x.FallbackPath = folder.Fallback;
                x.RetryAttempts = 1;
                x.RetryBaseDelay = TimeSpan.FromMilliseconds(10);
            })
            .ToOpenTelemetry(collector.Endpoint + "v1/logs"))))
        {
            logging.CreateLogger("Shop.Orders").LogError("Payment for order {OrderId} failed", 44);
            await logging.FlushAsync();
        }

        output.WriteLine($"The collector refused {collector.Take().Count} requests");
        foreach (var line in folder.Lines(Path.Combine("fallback", "OpenTelemetryTarget-{today}.jsonl")))
        {
            output.WriteLine($"  fallback: {JsonDocument.Parse(line).RootElement.GetProperty("message").GetString()}");
        }
    }

    /// <summary>
    /// Receives the OTLP exports and keeps their bodies. It does not decode Protobuf: strings travel in it as UTF-8,
    /// so the lesson looks for them in the bytes.
    /// </summary>
    private sealed class Collector : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly ConcurrentQueue<(string Path, string? Type, byte[] Body)> _requests = new();

        private Collector(WebApplication app) => _app = app;

        public string Endpoint { get; private set; } = "";

        public bool Fail { get; set; }

        public static async Task<Collector> StartAsync()
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.Protocols = HttpProtocols.Http1));
            var app = builder.Build();
            var collector = new Collector(app);
            app.Run(collector.HandleAsync);
            await app.StartAsync();
            collector.Endpoint = app.Urls.Single().TrimEnd('/') + "/";
            return collector;
        }

        public IReadOnlyList<(string Path, string? Type, byte[] Body)> Take()
        {
            var taken = new List<(string, string?, byte[])>();
            while (_requests.TryDequeue(out var request))
            {
                taken.Add(request);
            }

            return taken;
        }

        public void Print(TextWriter output, string service, params string[] messages)
        {
            var requests = Take();
            output.WriteLine($"  {requests.Count} request: {string.Join(", ", requests.Select(r => $"POST {r.Path} {r.Type}"))}");
            foreach (var (_, _, body) in requests)
            {
                output.WriteLine($"  service.name {service}: {Contains(body, service)}");
                foreach (var message in messages)
                {
                    output.WriteLine($"  \"{message}\": {Contains(body, message)}");
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        private static bool Contains(byte[] body, string text) => body.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

        private async Task HandleAsync(HttpContext context)
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            _requests.Enqueue((context.Request.Path, context.Request.ContentType, body.ToArray()));
            if (Fail)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            context.Response.ContentType = "application/x-protobuf";
        }
    }
}
