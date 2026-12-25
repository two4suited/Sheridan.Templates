using Azure.Messaging.ServiceBus;

namespace Aspire_StarterApplication._1.ApiService;

public record NewOrder(string? Item);

public record CustomerOrder(Guid Id, string Item, string Status, DateTimeOffset? ProcessedAt);

/// <summary>What goes on the "orders" queue. The worker has the same record.</summary>
public record OrderMessage(Guid Id, string Item);

/// <summary>What the worker puts on the "processed-orders" queue. The worker has the same record.</summary>
public record ProcessedOrderMessage(Guid Id, string Item, DateTimeOffset ProcessedAt);

/// <summary>
/// The latest orders, kept in memory: they are gone when the API restarts, and each replica of the API would have its
/// own. Use a database for orders that matter.
/// </summary>
public class OrderStore
{
    private const int Capacity = 20;

    private readonly Lock _lock = new();
    private readonly List<CustomerOrder> _orders = [];

    public void Add(CustomerOrder order)
    {
        lock (_lock)
        {
            _orders.Insert(0, order);
            if (_orders.Count > Capacity)
            {
                _orders.RemoveAt(Capacity);
            }
        }
    }

    public void Remove(Guid id)
    {
        lock (_lock)
        {
            _orders.RemoveAll(o => o.Id == id);
        }
    }

    public void Complete(ProcessedOrderMessage processed)
    {
        lock (_lock)
        {
            var index = _orders.FindIndex(o => o.Id == processed.Id);
            var order = new CustomerOrder(processed.Id, processed.Item, "Processed", processed.ProcessedAt);
            if (index >= 0)
            {
                _orders[index] = order;
            }
            else if (_orders.Count < Capacity)
            {
                // Sent before the API restarted. It goes last, so that it never pushes out a newer order. An order that
                // has already dropped off a full list stays off it.
                _orders.Add(order);
            }
        }
    }

    public CustomerOrder[] Newest()
    {
        lock (_lock)
        {
            return [.. _orders];
        }
    }
}

/// <summary>Reads the worker's answers from the "processed-orders" queue.</summary>
public sealed class ProcessedOrderReceiver(ServiceBusClient client, OrderStore store, ILogger<ProcessedOrderReceiver> logger) : IHostedService, IAsyncDisposable
{
    private readonly ServiceBusProcessor _processor = client.CreateProcessor("processed-orders");

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _processor.ProcessMessageAsync += args =>
        {
            // The message is completed when this returns.
            if (args.Message.Body.ToObjectFromJson<ProcessedOrderMessage>() is { } processed)
            {
                store.Complete(processed);
            }

            return Task.CompletedTask;
        };
        _processor.ProcessErrorAsync += args =>
        {
            logger.LogError(args.Exception, "Receiving from {Queue} failed ({Source}).", args.EntityPath, args.ErrorSource);
            return Task.CompletedTask;
        };
        await _processor.StartProcessingAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => _processor.StopProcessingAsync(cancellationToken);

    public ValueTask DisposeAsync() => _processor.DisposeAsync();
}
