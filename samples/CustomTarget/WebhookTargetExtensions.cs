using Mafesoft.Logging.Ostrakon;
using Microsoft.Extensions.Logging;

namespace CustomTarget;

/// <summary>Makes the webhook target look like a built-in one.</summary>
public static class WebhookTargetExtensions
{
    /// <summary>The key of the <c>Logging:Ostrakon</c> configuration section that turns the target on.</summary>
    public const string ConfigurationKey = "Webhook";

    /// <summary>Posts entries to a webhook.</summary>
    /// <param name="builder">The Ostrakon builder.</param>
    /// <param name="url">The webhook address.</param>
    /// <param name="minLevel">Only entries at this level or above are posted. Errors by default: a chat is not a log viewer.</param>
    public static OstrakonBuilder ToWebhook(this OstrakonBuilder builder, string url, LogLevel minLevel = LogLevel.Error)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var address = new Uri(url, UriKind.Absolute);
        return builder.To(new WebhookTarget(address), minLevel);
    }

    /// <summary>
    /// Lets <c>appsettings.json</c> turn the target on with <c>"Logging": { "Ostrakon": { "Webhook": "https://..." } }</c>.
    /// Call it before the host is built.
    /// </summary>
    /// <remarks>
    /// The section is read when the logger provider is created, after the service container is built,
    /// so what a key does must not register services: <see cref="ToWebhook"/> needs none.
    /// </remarks>
    public static void RegisterWebhookKey()
        => OstrakonConfiguration.RegisterKey(ConfigurationKey, static (builder, url) => builder.ToWebhook(url));
}
