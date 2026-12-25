using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// The "todoitems" resource of the AppHost, which is the "items" container. The connection string has a key for the local emulator, and only the account's
// address on Azure, where the API signs in with its managed identity. The client handles both.
builder.AddAzureCosmosContainer("todoitems", configureClientOptions: (_, options) =>
    options.UseSystemTextJsonSerializerWithOptions = JsonSerializerOptions.Web);

// Add services to the container.
builder.Services.AddProblemDetails();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Adds the sample to-dos that are missing before the API takes requests.
await SampleData.AddAsync(app.Services.GetRequiredService<Container>(), app.Logger);

// Configure the HTTP request pipeline.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/", () => "API service is running. Navigate to /todos to see sample data.");

// The newest to-dos. Each item is in a partition of its own, so this query reads them all.
app.MapGet("/todos", async (Container items, CancellationToken cancellationToken) =>
{
    using var iterator = items.GetItemQueryIterator<Todo>("SELECT TOP 20 * FROM c ORDER BY c.createdAt DESC");
    var todos = new List<Todo>();
    while (iterator.HasMoreResults)
    {
        todos.AddRange(await iterator.ReadNextAsync(cancellationToken));
    }

    return todos;
})
.WithName("GetTodos");

// The API is only reachable from inside the app. Require authentication before you expose it.
app.MapPost("/todos", async Task<IResult> (NewTodo todo, Container items, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(todo.Title))
    {
        return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["title"] = ["A title is required."] });
    }

    var item = new Todo(Guid.NewGuid().ToString(), todo.Title, todo.IsDone, DateTimeOffset.UtcNow);
    await items.CreateItemAsync(item, new PartitionKey(item.Id), cancellationToken: cancellationToken);
    return TypedResults.Created("/todos", item);
})
.WithName("AddTodo");

app.MapDefaultEndpoints();

app.Run();

record NewTodo(string? Title, bool IsDone = false);

// "id" is the partition key of the container.
record Todo(string Id, string Title, bool IsDone, DateTimeOffset CreatedAt);

static class SampleData
{
    private const int Attempts = 5;

    // The API starts even when the database turns it away for a while: a new role assignment takes some minutes to
    // apply (403), and Cosmos DB can throttle (429) or be unavailable (503). The samples are then added by a later start.
    public static async Task AddAsync(Container items, ILogger logger)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await AddMissingAsync(items);
                return;
            }
            catch (CosmosException exception) when (exception.StatusCode is
                HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                if (attempt == Attempts)
                {
                    logger.LogWarning(exception, "The sample to-dos were not added.");
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(attempt));
            }
        }
    }

    private static async Task AddMissingAsync(Container items)
    {
        string[] titles = ["Create the app", "Run it with the Cosmos DB emulator", "Deploy it to Azure"];
        for (var i = 0; i < titles.Length; i++)
        {
            var todo = new Todo($"sample-{i + 1}", titles[i], i == 0, DateTimeOffset.UtcNow);
            try
            {
                await items.CreateItemAsync(todo, new PartitionKey(todo.Id));
            }
            catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
            {
                // Added by an earlier start, or by another replica.
            }
        }
    }
}
