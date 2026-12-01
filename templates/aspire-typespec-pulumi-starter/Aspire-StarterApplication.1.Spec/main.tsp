import "@typespec/http";
import "./client.tsp";

using Http;

// The contract for the API. `dotnet build` generates the server code in the Contracts project
// and the C# client in the Client project from this file.

/** A small to-do list API. */
@service(#{ title: "Todo API" })
// Anyone can call. Without this, every operation requires a signed-in caller.
#suppress "@typespec/http-client-csharp/unsupported-auth" "The API is anonymous."
@useAuth(NoAuth)
namespace TodoApi;

/** Something to do. */
model TodoItem {
  @visibility(Lifecycle.Read) id: int32;
  @minLength(1) @maxLength(100) title: string;
  isComplete: boolean;
}

/** No to-do has that id. */
model TodoNotFound {
  @statusCode status: 404;
}

@route("/todos")
interface Todos {
  /** Lists every to-do. */
  @get list(): TodoItem[];

  /** Gets one to-do. */
  @get read(@path id: int32): TodoItem | TodoNotFound;

  /** Adds a to-do. */
  @post create(@body todo: TodoItem): {
    @statusCode status: 201;
    @header location: string;
    @body created: TodoItem;
  };

  /** Replaces a to-do. */
  @put update(@path id: int32, @body todo: TodoItem): TodoItem | TodoNotFound;

  /** Removes a to-do. */
  @delete delete(@path id: int32): NoContentResponse | TodoNotFound;
}
