using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 3: the LogEntry every target receives: message and template, the arguments as properties, scopes,
/// the exception, the event id, and the entries of [LoggerMessage].
/// </summary>
public sealed partial class Lesson03WhatAnEntryCarries : ILesson
{
    public int Number => 3;

    public string Title => "What an entry carries";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        var target = new ListTarget();

        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x => x.FallbackPath = folder.Fallback)
            .To(target))))
        {
            var logger = logging.CreateLogger("Shop.Orders");

            // 1. A template with named holes: the arguments become properties, with their type.
            logger.LogInformation("Order {OrderId} created for {Customer}, total {Total}", 42, "Anna", 19.90m);

            // 2. Scopes: a dictionary adds properties, any other object is kept as text in Scope.
            using (logger.BeginScope(new Dictionary<string, object?> { ["RequestId"] = "r-7", ["OrderId"] = 0 }))
            using (logger.BeginScope("checkout"))
            {
                logger.LogInformation("Order {OrderId} paid", 42);   // the argument wins over the scope
            }

            // 3. An exception: the whole text is kept, stack trace included.
            try
            {
                throw new TimeoutException("The payment gateway did not answer.");
            }
            catch (TimeoutException ex)
            {
                logger.LogError(ex, "Payment for order {OrderId} failed", 43);
            }

            // 4. A source-generated method, [LoggerMessage]: the event id and name come with the entry.
            Log.OrderShipped(logger, 42, "BRT");
        }

        foreach (var entry in target.Entries)
        {
            output.WriteLine(Show.Entry(entry));
            output.WriteLine($"  template:   {entry.Template}");
            output.WriteLine($"  properties: {Show.Properties(entry)}");
            if (entry.EventId.Id != 0)
            {
                output.WriteLine($"  event:      {entry.EventId.Id} {entry.EventId.Name}");
            }

            if (entry.Exception is not null)
            {
                output.WriteLine($"  exception:  {Show.FirstLine(entry.Exception)}");
            }
        }

        // 5. The value of a property keeps its type, for the targets that store it as such.
        var total = target.Entries[0].Properties["Total"];
        output.WriteLine($"Total is a {total?.GetType().Name}");
    }

    private static partial class Log
    {
        [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Order {OrderId} shipped with {Carrier}")]
        public static partial void OrderShipped(ILogger logger, int orderId, string carrier);
    }
}
