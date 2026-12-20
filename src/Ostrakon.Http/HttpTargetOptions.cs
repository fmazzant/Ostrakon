namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Settings of the HTTP target. Only <see cref="Url"/> is required; every other setting has a default.
/// </summary>
public sealed class HttpTargetOptions
{
    /// <summary>The collection endpoint the batches are POSTed to, e.g. <c>https://logs.example.com/ingest</c>.</summary>
    public Uri? Url { get; set; }

    /// <summary>
    /// Headers sent with every request, e.g. <c>["Authorization"] = "Bearer ..."</c> or <c>["X-Api-Key"] = "..."</c>.
    /// Default: none.
    /// </summary>
    public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the body is compressed with gzip (<c>Content-Encoding: gzip</c>). Default: <see langword="true"/>.
    /// Turn it off only for an endpoint that cannot decompress requests.
    /// </summary>
    public bool Compress { get; set; } = true;

    /// <summary>How long one request may take. Default: 10 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
