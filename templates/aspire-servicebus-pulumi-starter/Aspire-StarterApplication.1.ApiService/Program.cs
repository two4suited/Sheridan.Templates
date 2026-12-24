using Aspire_StarterApplication._1.ApiService;
using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// The "messaging" Service Bus of the AppHost: the emulator locally, and the managed identity on Azure.
builder.AddAzureServiceBusClient("messaging");
builder.Services.AddSingleton<OrderStore>();
builder.Services.AddSingleton(services => services.GetRequiredService<ServiceBusClient>().CreateSender("orders"));
builder.Services.AddHostedService<ProcessedOrderReceiver>();

// Add services to the container.
builder.Services.AddProblemDetails();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

string[] summaries = ["Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"];

app.MapGet("/", () => "API service is running. Navigate to /weatherforecast to see sample data.");

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast");

// The API is only reachable from inside the app. Require authentication before you expose it.
app.MapPost("/orders", async Task<Results<Accepted<CustomerOrder>, ValidationProblem>> (NewOrder request, OrderStore store, ServiceBusSender sender, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Item) || request.Item.Length > 100)
    {
        return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["item"] = ["Name an item, in at most 100 characters."] });
    }

    var order = new CustomerOrder(Guid.NewGuid(), request.Item.Trim(), "Queued", null);
    store.Add(order);
    try
    {
        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(new OrderMessage(order.Id, order.Item)))
        {
            MessageId = order.Id.ToString(),
        };
        await sender.SendMessageAsync(message, cancellationToken);
    }
    catch
    {
        store.Remove(order.Id);
        throw;
    }

    return TypedResults.Accepted("/orders", order);
})
.WithName("AddOrder");

app.MapGet("/orders", (OrderStore store) => store.Newest())
.WithName("GetOrders");

app.MapDefaultEndpoints();

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
