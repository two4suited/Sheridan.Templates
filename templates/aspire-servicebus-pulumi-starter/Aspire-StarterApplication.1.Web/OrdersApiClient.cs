namespace Aspire_StarterApplication._1.Web;

public class OrdersApiClient(HttpClient httpClient)
{
    public async Task<Order[]> GetOrdersAsync(CancellationToken cancellationToken = default) =>
        await httpClient.GetFromJsonAsync<Order[]>("/orders", cancellationToken) ?? [];

    public async Task AddOrderAsync(string item, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("/orders", new { item }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

public record Order(Guid Id, string Item, string Status, DateTimeOffset? ProcessedAt);
