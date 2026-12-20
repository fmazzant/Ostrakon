using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 12: the HTTP target: one POST per batch, a JSON array compressed with gzip, an API key in a header;
/// the collection endpoint on the server, a Minimal API; an endpoint that refuses the key.
/// </summary>
public sealed class Lesson12ShippingLogsToAServer : ILesson
{
    public int Number => 12;

    public string Title => "Shipping logs to a server";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();

        // 1. The collection endpoint: a Minimal API that decompresses the body, checks the API key and keeps the entries.
        await using var server = await CollectionEndpoint.StartAsync(apiKey: "secret");
        output.WriteLine("A collection endpoint listens on http://127.0.0.1:<port>/ingest");

        // 2. ToHttp with the key in a header: two entries, a flush, one request.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x => x.FallbackPath = folder.Fallback)
            .ToHttp(server.Url, h => h.Headers["X-Api-Key"] = "secret"))))
        {
            var logger = logging.CreateLogger("Shop.Orders");
            logger.LogInformation("Order {OrderId} created for {Customer}", 42, "Anna");
            logger.LogWarning("Stock of {Product} is low", "pens");
            await logging.FlushAsync();
        }

        output.WriteLine("ToHttp(url), with an API key:");
        foreach (var request in server.Take())
        {
            output.WriteLine($"  {request.Method} {request.Path} {request.ContentType}, Content-Encoding {request.Encoding}: {request.Status}");
            foreach (var entry in request.Entries)
            {
                output.WriteLine($"  {Show.Json(entry)}");
            }
        }

        // 3. A wrong key: the endpoint answers 401, the batch is retried once, then saved in the fallback file.
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x =>
            {
                x.FallbackPath = folder.Fallback;
                x.RetryAttempts = 1;
                x.RetryBaseDelay = TimeSpan.FromMilliseconds(10);
            })
            .ToHttp(server.Url, h => h.Headers["X-Api-Key"] = "wrong"))))
        {
            logging.CreateLogger("Shop.Orders").LogError("Payment for order {OrderId} failed", 44);
            await logging.FlushAsync();
        }

        output.WriteLine("A wrong API key:");
        var refused = server.Take();
        output.WriteLine($"  {refused.Count} requests: {string.Join(", ", refused.Select(r => r.Status))}");
        foreach (var line in folder.Lines(Path.Combine("fallback", "HttpTarget-{today}.jsonl")))
        {
            output.WriteLine($"  fallback: {JsonDocument.Parse(line).RootElement.GetProperty("message").GetString()}");
        }
    }

    /// <summary>
    /// The endpoint a server of your own would expose: request decompression, an API key, the entries read as JSON.
    /// A real one would write them to its own logs, a database or a queue.
    /// </summary>
    private sealed class CollectionEndpoint : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly ConcurrentQueue<Request> _requests = new();

        private CollectionEndpoint(WebApplication app) => _app = app;

        public string Url { get; private set; } = "";

        public static async Task<CollectionEndpoint> StartAsync(string apiKey)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
            builder.Services.AddRequestDecompression();

            var app = builder.Build();
            var endpoint = new CollectionEndpoint(app);

            // Only for the lesson, to print it: the encoding as sent, before the decompression middleware removes it.
            app.Use((context, next) =>
            {
                context.Request.Headers["X-Original-Content-Encoding"] = context.Request.Headers.ContentEncoding;
                return next(context);
            });
            app.UseRequestDecompression();
            app.MapPost("/ingest", async (HttpRequest request) =>
            {
                // UseRequestDecompression has already decompressed the body and removed the Content-Encoding header.
                var encoding = request.Headers["X-Original-Content-Encoding"].ToString();
                if (request.Headers["X-Api-Key"] != apiKey)
                {
                    endpoint._requests.Enqueue(new Request(request.Method, request.Path, request.ContentType, encoding, "401 Unauthorized", []));
                    return Results.Unauthorized();
                }

                using var body = await JsonDocument.ParseAsync(request.Body);
                var entries = body.RootElement.EnumerateArray().Select(e => e.GetRawText()).ToArray();
                endpoint._requests.Enqueue(new Request(request.Method, request.Path, request.ContentType, encoding, "204 No Content", entries));
                return Results.NoContent();
            });
            await app.StartAsync();
            endpoint.Url = app.Urls.Single().TrimEnd('/') + "/ingest";
            return endpoint;
        }

        public IReadOnlyList<Request> Take()
        {
            var taken = new List<Request>();
            while (_requests.TryDequeue(out var request))
            {
                taken.Add(request);
            }

            return taken;
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private sealed record Request(string Method, string Path, string? ContentType, string Encoding, string Status, string[] Entries);
}
