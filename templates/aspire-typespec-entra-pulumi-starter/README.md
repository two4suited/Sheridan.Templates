# Aspire-StarterApplication.1

A Blazor frontend that signs users in with Microsoft Entra ID and calls an ASP.NET Core API described with [TypeSpec](https://typespec.io) on their behalf, orchestrated by Aspire and deployed to Azure Container Apps with Pulumi. The spec declares the security, the generated server enforces it, and the generated client sends the user's token.

## Prerequisites

- .NET 11 SDK
- Node.js 22 or later, with npm
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it and app registrations in its Entra ID tenant

## Run

```shell
aspire run
```

The first build installs the npm packages, so it needs access to the npm registry. Building also writes the API's OpenAPI document to `Spec/obj/openapi`. The app starts without any setup, but every page of the frontend redirects to a Microsoft sign-in page that can't work until you follow [Sign in locally](#sign-in-locally), and the API answers `401 Unauthorized`.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

Pulumi creates two app registrations with the rest of the infrastructure:

- `apiservice-entra` for the API, which exposes the `access_as_user` scope.
- `webfrontend-entra` for the frontend, with the redirect URIs of the deployed frontend and of `https://localhost` (and its `.dev.localhost` address, if the app was created with `--localhost-tld`). The deployed frontend proves its identity with the `webfrontend-identity` managed identity, so there is no client secret. Only the frontend's container app has that identity, so the API and apps you add later can't get tokens as the frontend.

The API answers `401 Unauthorized` without a valid token, and `403 Forbidden` when the token lacks the `access_as_user` scope.

Each user is asked to consent to `access_as_user` the first time they sign in, unless an administrator grants consent for the whole tenant on the frontend's registration. If your tenant doesn't allow users to consent, an administrator has to do that.

Entra ID can refuse a delete for a moment, so `aspire destroy` tries again by itself when it recognizes the error. If it still fails, run it again.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

The sample API keeps its data in memory, so read [Before production](#before-production) too.

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab. The comments at the top of the file list what to set up first: an identity that GitHub
signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It expects the app in the
root of the repository.

This app creates Entra app registrations, so the identity also needs the Microsoft Graph permission named there.

## Change the region

Resources are created in `eastus`. To use another region, set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "westeurope");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.

## Security

The spec, `Aspire-StarterApplication.1.Spec/main.tsp`, asks every operation for an OAuth2 token with the `access_as_user` scope:

```typespec
@useAuth(EntraId<["access_as_user"]>)
namespace TodoApi;
```

| Part | What it does |
|---|---|
| Generated server (`Contracts`) | Adds a JWT bearer handler named `EntraId`, after the model in the spec, and an authorization policy for each operation |
| `ApiService/Program.cs` | Configures that handler with the API's app registration, which the AppHost passes in the `AzureAd` section |
| Generated client (`Client`) | Takes an `AuthenticationTokenProvider`, and only sends tokens over HTTPS |
| `Web/SignedInUserTokenProvider.cs` | Gives the client a token for the signed-in user, with the scope of the API's registration |

To require another scope on an operation, declare it in the spec, on the app registration with `WithScope` in the AppHost, and ask for it in the frontend:

1. In the spec, add `@useAuth(EntraId<["access_as_user", "todos.write"]>)` to the operation.
2. In `AppHost.cs`, add `.WithScope("todos.write", "Change to-dos")` to `apiEntra`, and add `"todos.write"` to `.WithApiPermissions(apiEntra, ...)` on `webEntra`.

The deployed frontend asks for every scope it has a permission for, so it needs no change. For local runs, also pass the new scope to it: add a `DownstreamApis__apiservice-entra__Scopes__1` environment variable in `AppHost.cs`, beside the one ending in `__0`. To open an operation to anyone, put `@useAuth(NoAuth)` on it. See the generator's [authorization page](https://brianpsheridan.com/Sheridan.Typespec.Aspnet/authorization/) for roles, claims and policies. Routes that you add to the API yourself are not covered by the spec. The fallback policy in the API's `Program.cs` still requires the `access_as_user` scope for them: call `AllowAnonymous()` on a route to open it, or `RequireAuthorization(...)` with another policy.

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

## Sign in locally

Local runs use the app registrations that a deployment created, so deploy once first, preferably to an environment for development: `aspire deploy --environment dev`. The IDs are the Pulumi stack outputs `apiserviceEntraTenantId`, `apiserviceEntraClientId` and `webfrontendEntraClientId` (`pulumi stack output --stack <stack name>`; `pulumi stack ls --all` lists the stacks); you also find them under **App registrations** in the [Microsoft Entra admin center](https://entra.microsoft.com).

1. Create a client secret for the frontend, because a development machine has no managed identity. Use the Azure CLI, or **Certificates & secrets** in the admin center:

   ```shell
   az ad app credential reset --id <frontend client ID> --append --display-name local --query password --output tsv
   ```

2. Add the IDs and the secret to the user secrets of the AppHost, which passes them to the services:

   ```shell
   cd Aspire-StarterApplication.1.AppHost
   dotnet user-secrets set Entra:apiservice-entra:TenantId <tenant ID>
   dotnet user-secrets set Entra:apiservice-entra:ClientId <API client ID>
   dotnet user-secrets set Entra:webfrontend-entra:TenantId <tenant ID>
   dotnet user-secrets set Entra:webfrontend-entra:ClientId <frontend client ID>
   dotnet user-secrets set Entra:webfrontend-entra:ClientSecret <client secret>
   ```

3. Start the app again with `aspire run` and open the frontend at one of its `https` addresses. The registered ones are `https://localhost` and, if the app was created with `--localhost-tld`, the `.dev.localhost` address.

These values replace the placeholders in each service's `appsettings.Development.json`, so leave those files as they are.

The deployed frontend doesn't use the client secret, but whoever has it can act as that frontend's registration. Keep it out of source control, and delete it from the registration when you no longer need it. It expires after a year by default; `--end-date` makes that shorter.

## Before production

- The sample API keeps its data in memory, which is lost on restart and not shared between replicas. It is also shared by all users: nothing keeps one user's to-dos from another.
- Any user of your tenant can sign in. To limit who can, require user assignment on the frontend's enterprise application, or use roles.
- The frontend keeps tokens in memory. After a restart, or with more than one replica, users have to sign in again. Use a distributed token cache before scaling out.
- Health check endpoints are only mapped in development.
