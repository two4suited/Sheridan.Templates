# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core API described with [TypeSpec](https://typespec.io), orchestrated by Aspire and deployed to Azure Container Apps with Pulumi.

## Prerequisites

- .NET 11 SDK
- Node.js 22 or later, with npm
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

The first build installs the npm packages, so it needs access to the npm registry. They include `@typespec/openapi3` and the libraries it depends on, which write the API's OpenAPI document to `Spec/obj/openapi`.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed. The sample API allows anonymous calls and keeps its data in memory, so read [Before production](#before-production) first.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab. The comments at the top of the file list what to set up first: an identity that GitHub
signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It expects the app in the
root of the repository.

## Publish through API Management

If you created the app with `--use-api-management`, deploying also creates an [Azure API Management](https://learn.microsoft.com/azure/api-management/api-management-key-concepts) service in the Consumption SKU, with:

- an API named `todo-api` under the path `todo`, which needs no subscription key, whose operations are imported from the OpenAPI document that building the `Spec` project writes to `Spec/obj/openapi/openapi.json`;
- a backend that points at the API's container app.

`aspire run` doesn't change: API Management is only declared when publishing or deploying. The frontend calls the API directly, not through the gateway.

**The gateway makes the API public.** The sample API allows anonymous calls and needs no subscription key, so anyone who knows the address can read and change its data. See [Before production](#before-production).

`aspire publish` and `aspire deploy` fail unless you set who publishes the API, for example in `AppHost/appsettings.json`:

```json
"Parameters": {
  "publisherEmail": "you@example.com",
  "publisherName": "Your company"
}
```

Azure sends notices about the service to the email address. The environment variables `Parameters__publisherEmail` and `Parameters__publisherName` work too. To [deploy from GitHub Actions](#deploy-from-github-actions) without them in the file, add repository variables with these two names. User secrets are not read when publishing or deploying.

After a deploy, call the API through the gateway:

```shell
gateway=$(az apim list --resource-group <stack name>-shared-<environment> --query "[0].gatewayUrl" --output tsv)
curl "$gateway/todo/todos"
```

The `Location` header of a created todo is the path on the API, `/todos/<id>`, without the gateway's `todo` prefix. A client that follows it through the gateway gets a 404 unless it adds the prefix. To change the header, edit what `ApiService/Services/TodosService.cs` returns, or add an outbound policy to the API.

The gateway reads the OpenAPI document when you deploy, so deploy again after you change the spec. If you [version the spec](https://typespec.io/docs/libraries/versioning/guide/), there is a document for each version, such as `openapi.v1.json`: name the one to publish in `WithOpenApi` in `AppHost.cs`.

The service is named `<stack name>-apim-gateway-<environment>`, shortened if it's longer than 50 characters, and the name must be unique across Azure. If it's taken, choose another in `AppHost.cs`:

```csharp
apim.WithAzureName(AzureNameKind.ApiManagementService, "my-unique-name");
```

A deleted API Management service is kept for 48 hours, and its name stays taken. To deploy again under the same name sooner, for example after `aspire destroy`, [purge it](https://learn.microsoft.com/azure/api-management/soft-delete):

```shell
az apim deletedservice list --query "[].{name:name, location:location}" --output table
az apim deletedservice purge --service-name <service name> --location <location>
```

## Change the region

Resources are created in `eastus`. To use another region, set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "westeurope");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.

## Projects

| Project | Contents |
|---|---|
| `Spec` | The TypeSpec files. Building it generates the C# into `Contracts` and `Client` |
| `Contracts` | The generated server code: models, service interfaces, routes, validation |
| `ApiService` | The API host and your implementation of the service interfaces |
| `Client` | The generated C# client |
| `Web` | The Blazor frontend, which uses the client |
| `AppHost` | Aspire orchestration and the Pulumi resources |
| `ServiceDefaults` | Shared telemetry, health checks, resilience and service discovery |

## Change the API

1. Edit `Aspire-StarterApplication.1.Spec/main.tsp`.
2. Run `aspire run`, or `dotnet build` on the solution or a project. The code is regenerated when the TypeSpec files change; it is not committed. Do not add files to `Contracts` or `Client`: Git ignores everything there but the project file.
3. Fix what no longer compiles. A new operation adds a method to its service interface, which you implement in `ApiService/Services`. A new interface also needs a registration in `ApiService/Program.cs`.

An editor shows the new types after the build.

## Generators

- Server: [Sheridan.Typespec.Aspnet](https://brianpsheridan.com/Sheridan.Typespec.Aspnet/). Set `style` in `Spec/tspconfig.yaml` to `minimal` or `controllers`.
- Client: [`@typespec/http-client-csharp`](https://www.npmjs.com/package/@typespec/http-client-csharp), which is a prerelease. Its types are in the namespace `ClientNamespaceRoot.Client`, set in `Spec/client.tsp`.

Versions are pinned in `Spec/package.json` and `Spec/package-lock.json`. If you update the client generator, you may also need a newer `System.ClientModel` package in `Client`.

## Add authentication

The sample API allows anonymous calls. To start with users signing in with Microsoft Entra ID, and the API being called on their behalf, create the app from the [`aspire-typespec-entra-pulumi-starter`](https://github.com/two4suited/Sheridan.Templates/tree/main/templates/aspire-typespec-entra-pulumi-starter) template instead.

To require a bearer token (JWT) in this app:

1. In `Spec/main.tsp`, replace `@useAuth(NoAuth)` with `@useAuth(BearerAuth)`, and remove the comment and the `#suppress` line above it.
2. Tell the API whose tokens to accept, in the configuration section `Authentication:Schemes:BearerAuth`. It doesn't start without this. For an identity provider, set the authority and the audience, for example in `ApiService/appsettings.json`:

   ```json
   "Authentication": {
     "Schemes": {
       "BearerAuth": {
         "Authority": "https://login.example.com/",
         "ValidAudiences": [ "todo-api" ]
       }
     }
   }
   ```

   To try it locally without an identity provider, let the .NET SDK issue a token instead. This also writes the settings that make the API accept it:

   ```shell
   dotnet user-jwts create --project Aspire-StarterApplication.1.ApiService --scheme BearerAuth --output token
   ```

3. The generated client now asks for a credential, so `Web` no longer compiles. In `Web/Program.cs`, add `using System.ClientModel;` and pass the token to the client:

   ```csharp
   var token = builder.Configuration["TodoApi:Token"]
       ?? throw new InvalidOperationException("TodoApi:Token must contain a token for the API.");
   return new TodoApiClient(endpoint, new ApiKeyCredential(token), options).GetTodosClient();
   ```

   For the local token, store it in the user secrets of `Web`:

   ```shell
   dotnet user-secrets init --project Aspire-StarterApplication.1.Web
   dotnet user-secrets set TodoApi:Token <token> --project Aspire-StarterApplication.1.Web
   ```

User secrets only apply to local runs. For a deployed app, set `TodoApi__Token` on the frontend in the AppHost, from a secret parameter.

This sends the same token for every user of the frontend. To call the API as the signed-in user, sign users in and create the client with their access token.

## Before production

The sample API allows anonymous calls (see [Add authentication](#add-authentication)) and keeps its data in memory, which is lost on restart and not shared between replicas.

With `--use-api-management`:

- The API's container app has a public address of its own, so callers can bypass the gateway and its policies. Restricting it to the gateway's IP address isn't practical in the Consumption SKU, whose outbound addresses are shared and can change. Have the API check the caller instead: a secret header or a client certificate that a gateway policy adds, or a token of the gateway's [managed identity](https://learn.microsoft.com/azure/api-management/authentication-managed-identity-policy).
- The API in API Management needs no subscription key. To require one, set `subscriptionRequired: true` on `AddApi` in the AppHost.
- The Consumption SKU supports neither virtual networks nor private endpoints, and the first call after a quiet period is slow. See [the tiers](https://learn.microsoft.com/azure/api-management/api-management-features).
