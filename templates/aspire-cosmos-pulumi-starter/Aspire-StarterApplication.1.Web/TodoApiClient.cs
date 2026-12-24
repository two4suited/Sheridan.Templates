namespace Aspire_StarterApplication._1.Web;

public class TodoApiClient(HttpClient httpClient)
{
    public async Task<TodoItem[]> GetTodosAsync(CancellationToken cancellationToken = default) =>
        await httpClient.GetFromJsonAsync<TodoItem[]>("/todos", cancellationToken) ?? [];
}

public record TodoItem(string Id, string Title, bool IsDone, DateTimeOffset CreatedAt);
