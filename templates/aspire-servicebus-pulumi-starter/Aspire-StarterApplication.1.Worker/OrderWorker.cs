using Azure.Messaging.ServiceBus;

namespace Aspire_StarterApplication._1.Worker;

/// <summary>What the API puts on the "orders" queue. The API has the same record.</summary>
public record OrderMessage(Guid Id, string Item);

/// <summary>What goes back on the "processed-orders" queue. The API has the same record.</summary>
public record ProcessedOrderMessage(Guid Id, string Item, DateTimeOffset ProcessedAt);

/// <summary>
/// Handles the orders on the "orders" queue. A message is completed when the handler returns. When it throws, Service Bus
/// delivers the message again, and moves it to the dead-letter queue after too many attempts. A message can arrive more
/// than once, so handling it twice must do no harm.
/// </summary>
public sealed class OrderWorker(ServiceBusClient client, ILogger<OrderWorker> logger) : IHostedService, IAsyncDisposable
{
    private readonly ServiceBusProcessor _processor = client.CreateProcessor("orders");
    private readonly ServiceBusSender _sender = client.CreateSender("processed-orders");

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _processor.ProcessMessageAsync += HandleAsync;
        _processor.ProcessErrorAsync += args =>
        {
            logger.LogError(args.Exception, "Receiving from {Queue} failed ({Source}).", args.EntityPath, args.ErrorSource);
            return Task.CompletedTask;
        };
        await _processor.StartProcessingAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => _processor.StopProcessingAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _processor.DisposeAsync();
        await _sender.DisposeAsync();
    }

    private async Task HandleAsync(ProcessMessageEventArgs args)
    {
        var order = args.Message.Body.ToObjectFromJson<OrderMessage>()
            ?? throw new InvalidOperationException("The message has no order.");

        // Your work goes here.
        logger.LogInformation("Processing order {OrderId}.", order.Id);

        var processed = new ProcessedOrderMessage(order.Id, order.Item, DateTimeOffset.UtcNow);
        await _sender.SendMessageAsync(new ServiceBusMessage(BinaryData.FromObjectAsJson(processed)), args.CancellationToken);
    }
}
