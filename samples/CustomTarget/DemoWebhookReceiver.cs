using System.Net;
using System.Text.Json;

namespace CustomTarget;

/// <summary>
/// A stand-in for Teams or Slack, so the sample runs without a real webhook: it prints what it receives.
/// The first request fails with 503, to show that Ostrakon retries the batch.
/// </summary>
internal sealed class DemoWebhookReceiver : IDisposable
{
    private readonly HttpListener _listener = new();
    private int _requests;

    private DemoWebhookReceiver(Uri url)
    {
        // HttpListener wants a prefix ending with '/': listen on the whole host and port.
        _listener.Prefixes.Add($"{url.Scheme}://{url.Authority}/");
        _listener.Start();
        _ = Task.Run(ListenAsync);
    }

    /// <summary>Starts the receiver if the webhook points to this machine, otherwise returns null.</summary>
    public static DemoWebhookReceiver? StartIfLocal(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var address) && address.IsLoopback
            ? new DemoWebhookReceiver(address)
            : null;

    private async Task ListenAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                return; // stopped
            }

            using var response = context.Response;
            if (Interlocked.Increment(ref _requests) == 1)
            {
                Print(ConsoleColor.DarkYellow, "webhook  503 Service Unavailable (simulated outage, Ostrakon will retry)");
                response.StatusCode = (int)HttpStatusCode.ServiceUnavailable;
                continue;
            }

            using var body = await JsonDocument.ParseAsync(context.Request.InputStream);
            var text = body.RootElement.GetProperty("text").GetString();
            Print(ConsoleColor.Green, $"webhook  200 OK, message received:{Environment.NewLine}{Indent(text)}");
            response.StatusCode = (int)HttpStatusCode.OK;
        }
    }

    private static string Indent(string? text)
        => "         " + (text ?? "").Replace("\n", "\n         ");

    private static void Print(ConsoleColor color, string message)
    {
        lock (Console.Out)
        {
            Console.ForegroundColor = color;
            Console.WriteLine(message);
            Console.ResetColor();
        }
    }

    public void Dispose() => _listener.Close();
}
