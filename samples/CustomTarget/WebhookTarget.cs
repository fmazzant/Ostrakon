using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Mafesoft.Logging.Ostrakon;

namespace CustomTarget;

/// <summary>
/// Posts log entries to a webhook (Teams, Slack, Discord, ...) as <c>{ "text": "..." }</c>.
/// </summary>
/// <remarks>
/// The target only writes. Batching, the level filter, retries, the circuit breaker and the
/// fallback file are handled by Ostrakon: to ask for a retry, the target just throws.
/// </remarks>
public sealed class WebhookTarget(Uri url, HttpClient? http = null) : IOstrakonTarget
{
    // One client for the whole process, as recommended for long-lived objects: the target lives
    // as long as the logger provider. PooledConnectionLifetime picks up DNS changes.
    private static readonly HttpClient SharedClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    private readonly HttpClient _http = http ?? SharedClient;

    public async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        // One request per batch. If it fails, Ostrakon retries the whole batch,
        // so no entry is sent twice (which could happen with one request per entry).
        var text = new StringBuilder();
        foreach (var entry in batch)
        {
            text.Append('[').Append(entry.Level).Append("] ")
                .Append(entry.Category).Append(": ")
                .Append(entry.Message);

            if (entry.Exception is { } exception)
            {
                // Only the first line (type and message): a chat is not the place for stack traces,
                // the file target keeps them.
                var firstLine = exception.AsSpan();
                var end = firstLine.IndexOfAny('\r', '\n');
                text.Append(" -> ").Append(end < 0 ? firstLine : firstLine[..end]);
            }

            text.AppendLine();
        }

        using var response = await _http.PostAsJsonAsync(
            url, new WebhookMessage(text.ToString().TrimEnd()), WebhookJsonContext.Default.WebhookMessage, ct);

        // A non-success status becomes an exception, which tells Ostrakon to retry.
        response.EnsureSuccessStatusCode();
    }
}

/// <summary>The payload accepted by most chat webhooks.</summary>
public sealed record WebhookMessage(string Text);

// Source-generated serialization: no reflection, so the target also works with Native AOT.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WebhookMessage))]
internal sealed partial class WebhookJsonContext : JsonSerializerContext;
