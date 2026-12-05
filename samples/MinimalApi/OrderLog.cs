namespace MinimalApi;

/// <summary>
/// Source-generated log methods work with Ostrakon unchanged: they go through the standard ILogger.
/// </summary>
internal static partial class OrderLog
{
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Order {OrderId} read")]
    public static partial void OrderRead(ILogger logger, int orderId);
}
