using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>
/// Chapter 10: the TraceId and SpanId of every entry, from Activity.Current: the logs of one request found together,
/// and next to its trace.
/// </summary>
public sealed class Lesson10TracesAndSpans : ILesson
{
    public int Number => 10;

    public string Title => "Traces and spans";

    public async Task RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var folder = new LessonFolder();
        var target = new ListTarget();

        // 1. An ActivitySource, and a listener that wants its activities: in an application, ASP.NET Core and
        //    OpenTelemetry tracing do this part.
        using var source = new ActivitySource("Shop");
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "Shop",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);

        string? requestTrace, requestSpan, paymentSpan;
        await using (var logging = LessonLogging.Create(l => l.AddOstrakon(o => o
            .Configure(x => x.FallbackPath = folder.Fallback)
            .To(target))))
        {
            var logger = logging.CreateLogger("Shop.Orders");

            logger.LogInformation("Service started");                                   // 2. no activity

            using (var request = source.StartActivity("POST /orders"))                  // 3. a request
            {
                requestTrace = request?.TraceId.ToHexString();
                requestSpan = request?.SpanId.ToHexString();
                logger.LogInformation("Order {OrderId} created", 42);

                using (var payment = source.StartActivity("charge card"))               // 4. a child span
                {
                    paymentSpan = payment?.SpanId.ToHexString();
                    logger.LogInformation("Card charged for order {OrderId}", 42);
                }

                logger.LogInformation("Order {OrderId} confirmed", 42);
            }
        }

        // 5. The ids are random: the lesson names them after the activity they come from.
        string Name(string? id) =>
            id is null ? "none" :
            id == requestTrace ? "the trace of the request" :
            id == requestSpan ? "the span of the request" :
            id == paymentSpan ? "the span of the payment" :
            "another";

        foreach (var entry in target.Entries)
        {
            output.WriteLine(Show.Entry(entry));
            output.WriteLine($"  TraceId: {Name(entry.TraceId)}");
            output.WriteLine($"  SpanId:  {Name(entry.SpanId)}");
        }

        output.WriteLine($"A W3C trace id is {requestTrace?.Length} hex digits, a span id {requestSpan?.Length}");
    }
}
