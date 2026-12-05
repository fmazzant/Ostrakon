using MinimalApi;

var builder = WebApplication.CreateBuilder(args);

// The one line. Targets come from the "Logging:Ostrakon" section of appsettings.json;
// without that section, logs go to JSON Lines files in ./logs.
builder.Logging.AddOstrakon();

var app = builder.Build();

app.MapGet("/", () => Results.Text("""
    Ostrakon MinimalApi sample

    POST /orders?customer=Anna   structured log with a scope
    GET  /orders/42              source-generated log ([LoggerMessage])
    GET  /fail                   error log with an exception

    Logs are written to the "logs" folder next to the application (bin/.../logs).
    """));

app.MapPost("/orders", (string customer, ILogger<Program> logger) =>
{
    var orderId = Random.Shared.Next(1000, 9999);

    // Scope values are added to every entry logged inside the scope.
    using (logger.BeginScope(new Dictionary<string, object?> { ["Customer"] = customer }))
    {
        logger.LogInformation("Order {OrderId} created", orderId);
        logger.LogDebug("Order {OrderId} queued for shipping", orderId);
    }

    return Results.Created($"/orders/{orderId}", new { orderId, customer });
});

app.MapGet("/orders/{id:int}", (int id, ILogger<Program> logger) =>
{
    OrderLog.OrderRead(logger, id);
    return Results.Ok(new { orderId = id, status = "Shipped" });
});

app.MapGet("/fail", (ILogger<Program> logger) =>
{
    try
    {
        throw new InvalidOperationException("The warehouse service did not answer.");
    }
    catch (InvalidOperationException ex)
    {
        logger.LogError(ex, "Could not reserve stock for order {OrderId}", 42);
        return Results.Problem("Stock reservation failed.");
    }
});

app.Run();
