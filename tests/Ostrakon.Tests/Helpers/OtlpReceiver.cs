using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;

namespace Ostrakon.Tests.Helpers;

/// <summary>
/// A fake OTLP endpoint on a free local port: it records every export request and answers like a collector,
/// or with an error when <see cref="Fail"/> is set. Protobuf is not decoded: tests look for the bytes
/// they expect (strings are stored as UTF-8, timestamps and ids as raw bytes).
/// </summary>
internal sealed class OtlpReceiver : IAsyncDisposable
{
    private readonly WebApplication _app;

    private OtlpReceiver(WebApplication app, bool grpc)
    {
        _app = app;
        Grpc = grpc;
    }

    public bool Grpc { get; }

    public ConcurrentQueue<Request> Requests { get; } = new();

    /// <summary>When set, every export is answered with an error (HTTP 400, or gRPC status INVALID_ARGUMENT).</summary>
    public bool Fail { get; set; }

    public Uri Endpoint { get; private set; } = null!;

    /// <summary>Starts a receiver: HTTP/2 without TLS for gRPC, HTTP/1.1 for HTTP/protobuf.</summary>
    public static async Task<OtlpReceiver> StartAsync(bool grpc)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l =>
            l.Protocols = grpc ? HttpProtocols.Http2 : HttpProtocols.Http1));

        var app = builder.Build();
        var receiver = new OtlpReceiver(app, grpc);
        app.Run(receiver.HandleAsync);
        await app.StartAsync();
        receiver.Endpoint = new Uri(app.Urls.Single());
        return receiver;
    }

    public byte[] SingleBody() => Assert.Single(Requests).Body;

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private async Task HandleAsync(HttpContext context)
    {
        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body);
        Requests.Enqueue(new Request(context.Request.Path, context.Request.ContentType, body.ToArray()));

        if (Grpc)
        {
            context.Response.ContentType = "application/grpc";
            if (Fail)
            {
                // A "trailers-only" error: the status is in the headers and there is no body.
                context.Response.Headers["grpc-status"] = "3";
                return;
            }

            // An empty ExportLogsServiceResponse in a gRPC frame (no compression, length 0).
            await context.Response.Body.WriteAsync(new byte[5]);
            context.Response.AppendTrailer("grpc-status", "0");
            return;
        }

        if (Fail)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        context.Response.ContentType = "application/x-protobuf";
    }

    internal sealed record Request(string Path, string? ContentType, byte[] Body);
}
