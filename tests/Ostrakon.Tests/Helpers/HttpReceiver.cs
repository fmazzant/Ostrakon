using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Ostrakon.Tests.Helpers;

/// <summary>
/// A fake collection endpoint on a free local port: it records every request, with its body decompressed, and
/// answers 204, or <see cref="StatusCode"/> when it is set.
/// </summary>
internal sealed class HttpReceiver : IAsyncDisposable
{
    private readonly WebApplication _app;

    private HttpReceiver(WebApplication app) => _app = app;

    public ConcurrentQueue<Request> Requests { get; } = new();

    /// <summary>When set, every request is answered with this status code.</summary>
    public int? StatusCode { get; set; }

    public Uri Url { get; private set; } = null!;

    public static async Task<HttpReceiver> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));

        var app = builder.Build();
        var receiver = new HttpReceiver(app);
        app.Run(receiver.HandleAsync);
        await app.StartAsync();
        receiver.Url = new Uri(new Uri(app.Urls.Single()), "/ingest");
        return receiver;
    }

    public Request Single() => Assert.Single(Requests);

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private async Task HandleAsync(HttpContext context)
    {
        using var raw = new MemoryStream();
        await context.Request.Body.CopyToAsync(raw);
        var compressed = context.Request.Headers.ContentEncoding.ToString() == "gzip";

        using var body = new MemoryStream();
        raw.Position = 0;
        if (compressed)
        {
            await using var gzip = new GZipStream(raw, CompressionMode.Decompress);
            await gzip.CopyToAsync(body);
        }
        else
        {
            await raw.CopyToAsync(body);
        }

        var headers = context.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        Requests.Enqueue(new Request(context.Request.Method, context.Request.Path, context.Request.ContentType, compressed, headers, body.ToArray()));
        context.Response.StatusCode = StatusCode ?? StatusCodes.Status204NoContent;
    }

    internal sealed record Request(string Method, string Path, string? ContentType, bool Compressed, IReadOnlyDictionary<string, string> Headers, byte[] Body)
    {
        /// <summary>The entries of the body, a JSON array.</summary>
        public JsonElement[] Entries()
        {
            using var document = JsonDocument.Parse(Body);
            return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToArray();
        }
    }
}
