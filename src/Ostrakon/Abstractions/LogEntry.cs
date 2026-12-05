using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// An immutable log event, already enriched and ready to serialize.
/// Every target receives the same object.
/// </summary>
/// <param name="Timestamp">When the event was logged (UTC).</param>
/// <param name="Level">The log level.</param>
/// <param name="Category">The logger category, e.g. <c>MyApp.Orders.OrderService</c>.</param>
/// <param name="EventId">The event id passed to the logger.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="Template">The message template, e.g. <c>Order {OrderId} created</c>, when available.</param>
/// <param name="Properties">Message arguments, scope values and enricher values.</param>
/// <param name="Exception">The exception's <see cref="System.Exception.ToString"/>, if any.</param>
/// <param name="TraceId">The trace id of <see cref="System.Diagnostics.Activity.Current"/>, if any.</param>
/// <param name="SpanId">The span id of <see cref="System.Diagnostics.Activity.Current"/>, if any.</param>
public sealed record LogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Category,
    EventId EventId,
    string Message,
    string? Template,
    IReadOnlyDictionary<string, object?> Properties,
    string? Exception,
    string? TraceId,
    string? SpanId);
