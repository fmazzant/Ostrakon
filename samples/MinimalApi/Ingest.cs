using System.Text.Json;

namespace MinimalApi;

/// <summary>
/// A collection endpoint for the HTTP target of Ostrakon (ToHttp): the logs of samples/MauiSample, or of any other
/// application, arrive here, one POST per batch, a gzip-compressed JSON array of entries.
/// </summary>
public static class Ingest
{
    /// <summary>
    /// Maps <c>POST {pattern}</c>. The request decompression middleware takes care of gzip; the entries are logged again
    /// through this server's own logger, category <c>Ingest</c>, so they end up in its files next to its own entries.
    /// </summary>
    public static void MapIngest(this WebApplication app, string pattern)
    {
        app.MapPost(pattern, async (HttpRequest request, IConfiguration configuration, ILoggerFactory loggers) =>
        {
            // A sample key, in appsettings.json. A real endpoint keeps it with its secrets and limits the requests.
            if (request.Headers["X-Api-Key"] != configuration["Ingest:ApiKey"])
            {
                return Results.Unauthorized();
            }

            var logger = loggers.CreateLogger("Ingest");
            using var body = await JsonDocument.ParseAsync(request.Body);
            foreach (var entry in body.RootElement.EnumerateArray())
            {
                var level = Enum.TryParse<LogLevel>(entry.GetProperty("level").GetString(), out var parsed) ? parsed : LogLevel.Information;
                var properties = entry.TryGetProperty("properties", out var values) ? values : default;
                logger.Log(
                    level,
                    "{ClientCategory}: {ClientMessage} ({Platform}, session {SessionId})",
                    entry.GetProperty("category").GetString(),
                    entry.GetProperty("message").GetString(),
                    Text(properties, "Platform"),
                    Text(properties, "SessionId"));
            }

            return Results.NoContent();
        });
    }

    private static string? Text(JsonElement properties, string name)
        => properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(name, out var value) ? value.ToString() : null;
}
