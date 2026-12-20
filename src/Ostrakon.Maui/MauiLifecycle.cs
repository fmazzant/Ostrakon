using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui;
using Microsoft.Maui.Handlers;
using MauiWindow = Microsoft.Maui.Controls.Window;

namespace Mafesoft.Logging.Ostrakon.Maui;

/// <summary>
/// Flushes Ostrakon when a window of the app is stopped (the app goes to the background) or destroyed: Android and
/// iOS may suspend or kill an app in the background without warning, and the entries still in memory would be lost.
/// </summary>
/// <remarks>
/// It hooks every window through the mapper of the window handler, the cross-platform way to reach the windows an
/// app creates; the services, and so the Ostrakon provider, come from the handler's context.
/// </remarks>
internal static class MauiLifecycle
{
    private static readonly Lock s_lock = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MauiWindow, object> s_attached = [];
    private static TimeSpan s_timeout = TimeSpan.FromSeconds(2);
    private static bool s_registered;

    /// <summary>Hooks the windows the app will create; the last timeout set wins.</summary>
    public static void Register(TimeSpan timeout)
    {
        lock (s_lock)
        {
            s_timeout = timeout;
            if (s_registered)
            {
                return;
            }

            s_registered = true;
        }

        WindowHandler.Mapper.AppendToMapping("OstrakonFlushOnBackground", static (handler, window) =>
        {
            if (window is MauiWindow controlsWindow && handler.MauiContext?.Services is { } services)
            {
                Attach(controlsWindow, () => FlushAsync(services));
            }
        });
    }

    /// <summary>Flushes with <paramref name="flush"/> when <paramref name="window"/> is stopped or destroyed; once per window.</summary>
    public static void Attach(MauiWindow window, Func<Task> flush)
    {
        if (!s_attached.TryAdd(window, flush))
        {
            return;
        }

        window.Stopped += (_, _) => _ = Run(flush);
        window.Destroying += (_, _) => _ = Run(flush);
    }

    /// <summary>Flushes every Ostrakon provider of the app, within the timeout.</summary>
    public static async Task FlushAsync(IServiceProvider services)
    {
        using var timeout = new CancellationTokenSource(s_timeout);
        foreach (var provider in services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>())
        {
            await provider.FlushAsync(timeout.Token).ConfigureAwait(false);
        }
    }

    // An event handler must never throw: a failed flush leaves the entries to the next one.
    private static async Task Run(Func<Task> flush)
    {
        try
        {
            await flush().ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}
