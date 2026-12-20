using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// POSTs each batch to a collection endpoint as a JSON array, compressed with gzip.
/// </summary>
/// <remarks>
/// Each element of the array is the JSON object of the JSON Lines files: <c>timestamp</c>, <c>level</c>,
/// <c>category</c>, <c>eventId</c>, <c>eventName</c>, <c>message</c>, <c>template</c>, <c>properties</c>,
/// <c>exception</c>, <c>traceId</c>, <c>spanId</c>, each written only when it has a value. A response other than
/// 2xx, a timeout or a network error throws, so Ostrakon retries the batch and, if the endpoint stays down,
/// writes it to the fallback file.
/// </remarks>
public sealed class HttpTarget : OstrakonTarget
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly HttpTargetOptions _options;
    private readonly Func<HttpMessageHandler> _handlerFactory;
    private HttpClient? _client;

    /// <summary>Creates an HTTP target.</summary>
    /// <param name="options">The settings; <see cref="HttpTargetOptions.Url"/> is required.</param>
    public HttpTarget(HttpTargetOptions options)
        : this(options, CreateHandler)
    {
    }

    internal HttpTarget(HttpTargetOptions options, Func<HttpMessageHandler> handlerFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        var url = options.Url ?? throw new ArgumentException("The URL of the collection endpoint is required.", nameof(options));
        if (!url.IsAbsoluteUri || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException($"'{url}' is not an absolute http or https URL.", nameof(options));
        }

        _options = options;
        _handlerFactory = handlerFactory;
        Url = url;
    }

    /// <summary>The endpoint the batches are POSTed to.</summary>
    public Uri Url { get; }

    /// <inheritdoc />
    public override ValueTask InitializeAsync(CancellationToken ct)
    {
        _client ??= new HttpClient(_handlerFactory(), disposeHandler: true)
        {
            Timeout = _options.Timeout > TimeSpan.Zero ? _options.Timeout : System.Threading.Timeout.InfiniteTimeSpan,
        };
        return default;
    }

    /// <inheritdoc />
    public override async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        if (batch.Count == 0)
        {
            return;
        }

        if (_client is null)
        {
            await InitializeAsync(ct).ConfigureAwait(false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = CreateContent(batch) };
        foreach (var (name, value) in _options.Headers)
        {
            // Content headers (such as Content-Language) are refused by the request headers.
            if (!request.Headers.TryAddWithoutValidation(name, value))
            {
                request.Content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        using var response = await _client!.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"The endpoint {Url} answered {(int)response.StatusCode} {response.ReasonPhrase}.",
                inner: null,
                response.StatusCode);
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        _client = null;
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>The body: a JSON array of the entries, gzip-compressed unless <see cref="HttpTargetOptions.Compress"/> is off.</summary>
    internal ByteArrayContent CreateContent(IReadOnlyList<LogEntry> batch)
    {
        var body = new MemoryStream();
        var stream = _options.Compress ? new GZipStream(body, CompressionLevel.Fastest, leaveOpen: true) : (Stream)body;
        using (var writer = new StreamWriter(stream, s_utf8, bufferSize: 16 * 1024, leaveOpen: true))
        {
            writer.Write('[');
            for (var i = 0; i < batch.Count; i++)
            {
                if (i > 0)
                {
                    writer.Write(',');
                }

                OstrakonFormatters.JsonLines.Format(batch[i], writer);
            }

            writer.Write(']');
        }

        if (stream is GZipStream gzip)
        {
            gzip.Dispose(); // writes the end of the gzip stream; the body stays open
        }

        var content = new ByteArrayContent(body.GetBuffer(), 0, (int)body.Length);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        if (_options.Compress)
        {
            content.Headers.ContentEncoding.Add("gzip");
        }

        return content;
    }

    // On Android and iOS the default handler is the platform's own (proxy, certificates, VPN); on servers a pooled
    // SocketsHttpHandler that renews its connections, so a long-lived target follows DNS changes.
    private static HttpMessageHandler CreateHandler()
        => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst()
            ? new HttpClientHandler()
            : new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
}
