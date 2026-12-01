using Aspire_StarterApplication._1.Contracts;

namespace Aspire_StarterApplication._1.ApiService.Services;

/// <summary>
/// Implements the interface generated from the TypeSpec <c>Todos</c> interface. The to-dos are
/// held in memory, so they are lost on restart and are not shared between replicas.
/// </summary>
public class TodosService : ITodosService
{
    private readonly Lock _lock = new();
    private readonly SortedDictionary<int, TodoItem> _todos = new()
    {
        [1] = new TodoItem { Id = 1, Title = "Edit main.tsp", IsComplete = false },
        [2] = new TodoItem { Id = 2, Title = "Build to regenerate the code", IsComplete = false },
    };
    private int _lastId = 2;

    public Task<TodosListResult> ListAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<TodosListResult>(new TodosListResult.Ok([.. _todos.Values]));
        }
    }

    public Task<TodosReadResult> ReadAsync(int id, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<TodosReadResult>(
                _todos.TryGetValue(id, out var todo)
                    ? new TodosReadResult.Ok(todo)
                    : new TodosReadResult.NotFound());
        }
    }

    public Task<TodosCreateResult> CreateAsync(TodoItemCreate todo, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var created = new TodoItem { Id = ++_lastId, Title = todo.Title, IsComplete = todo.IsComplete };
            _todos[created.Id] = created;
            return Task.FromResult<TodosCreateResult>(new TodosCreateResult.Created(created, $"/todos/{created.Id}"));
        }
    }

    public Task<TodosUpdateResult> UpdateAsync(int id, TodoItemCreateOrUpdate todo, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (!_todos.ContainsKey(id))
            {
                return Task.FromResult<TodosUpdateResult>(new TodosUpdateResult.NotFound());
            }

            var updated = new TodoItem { Id = id, Title = todo.Title, IsComplete = todo.IsComplete };
            _todos[id] = updated;
            return Task.FromResult<TodosUpdateResult>(new TodosUpdateResult.Ok(updated));
        }
    }

    public Task<TodosDeleteResult> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<TodosDeleteResult>(
                _todos.Remove(id) ? new TodosDeleteResult.NoContent() : new TodosDeleteResult.NotFound());
        }
    }
}
