import "@typespec/http";

using Http;

// The contract for the API. `dotnet build` generates the server code in the Contracts project
// and the C# client in the ApiClient project from this file.

/** A small to-do list API. */
@service(#{ title: "Todo API" })
// Anyone can call. Without this, every operation requires a signed-in caller.
#suppress "@typespec/http-client-csharp/unsupported-auth" "The API is anonymous."
@useAuth(NoAuth)
namespace TodoApi;

/** Something to do. */
model Todo {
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
  @get list(): Todo[];

  /** Gets one to-do. */
  @get read(@path id: int32): Todo | TodoNotFound;

  /** Adds a to-do. */
  @post create(@body todo: Todo): {
    @statusCode status: 201;
    @header location: string;
    @body created: Todo;
  };

  /** Replaces a to-do. */
  @put update(@path id: int32, @body todo: Todo): Todo | TodoNotFound;

  /** Removes a to-do. */
  @delete delete(@path id: int32): NoContentResponse | TodoNotFound;
}
