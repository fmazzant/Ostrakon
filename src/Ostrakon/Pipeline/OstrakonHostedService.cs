using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Flushes pending entries when the host stops, within <see cref="OstrakonOptions.ShutdownTimeout"/>.
/// Outside the generic host, disposing the logger factory does the same.
/// </summary>
internal sealed class OstrakonHostedService(IEnumerable<ILoggerProvider> providers) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var provider in providers.OfType<OstrakonLoggerProvider>())
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(provider.Options.ShutdownTimeout);
            await provider.FlushAsync(timeout.Token).ConfigureAwait(false);
        }
    }
}
