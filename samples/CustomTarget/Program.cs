using CustomTarget;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Lets appsettings.json turn the target on: "Logging": { "Ostrakon": { "Webhook": "https://..." } }.
// Keys must be registered before the host is built.
WebhookTargetExtensions.RegisterWebhookKey();

var builder = Host.CreateApplicationBuilder(args);

// Only Ostrakon, so the console shows what the webhook receives.
builder.Logging.ClearProviders();
builder.Logging.AddOstrakon();

// The same setup in code, without appsettings.json:
// builder.Logging.AddOstrakon(o => o.ToFile().ToWebhook("https://example.webhook.office.com/..."));

// Without a real Teams or Slack webhook, a local receiver prints what would be posted.
using var receiver = DemoWebhookReceiver.StartIfLocal(builder.Configuration["Logging:Ostrakon:Webhook"]);

using var host = builder.Build();
await host.StartAsync();

var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("CustomTarget.Orders");

// Below Error: written to the file only.
logger.LogInformation("Order {OrderId} created for {Customer}", 1001, "Anna");
logger.LogWarning("Order {OrderId} paid late", 1001);

// Error and above: written to the file and posted to the webhook, in one batch.
try
{
    throw new TimeoutException("The payment gateway did not answer within 30 seconds.");
}
catch (TimeoutException ex)
{
    logger.LogError(ex, "Payment for order {OrderId} failed", 1002);
}
logger.LogCritical("Order queue stopped: {Pending} orders pending", 17);

// Stopping the host flushes Ostrakon: pending entries are written before the process exits.
await host.StopAsync();

Console.WriteLine($"Every entry is also in {Path.Combine(AppContext.BaseDirectory, "logs")}");
