import "@typespec/http";
import "./client.tsp";

using Http;

// The contract for the API. `dotnet build` generates the server code in the Contracts project
// and the C# client in the Client project from this file.

/** A small to-do list API. */
@service(#{ title: "Todo API" })
// Every operation needs an access token from Microsoft Entra ID with the access_as_user scope: the API answers
// 401 without a valid token and 403 without the scope. The AppHost declares the same scope on the API's app
// registration, and the API's Program.cs says which tokens the EntraId scheme accepts.
@useAuth(EntraId<["access_as_user"]>)
namespace TodoApi;

/**
 * Sign-in with Microsoft Entra ID. The addresses are those of the public cloud, for any tenant; they are
 * only used to describe the API, such as in its OpenAPI document.
 */
model EntraId<Scopes extends string[]>
  is OAuth2Auth<
    [
      {
        type: OAuth2FlowType.authorizationCode;
        authorizationUrl: "https://login.microsoftonline.com/common/oauth2/v2.0/authorize";
        tokenUrl: "https://login.microsoftonline.com/common/oauth2/v2.0/token";
      }
    ],
    Scopes
  >;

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
