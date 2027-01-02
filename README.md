# Sheridan.Templates

A collection of project templates, starting with .NET.

**Documentation:** [brianpsheridan.com/Sheridan.Templates](https://brianpsheridan.com/Sheridan.Templates/) describes every template and lists what changed in them.

## Create an app

You need:

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- For the TypeSpec and React templates: Node.js 22.12 or later, with npm
- For the PostgreSQL, Service Bus, Cosmos DB, multi-stack and private network templates, and for local runs with a Redis cache: Docker or Podman
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman, and an Azure subscription. Each template's README lists anything more.

Clone this repository, and create an app with the Aspire CLI, which asks for the template's options:

```shell
git clone https://github.com/two4suited/Sheridan.Templates.git
aspire new --template-path ./Sheridan.Templates/templates/aspire-azure-pulumi-starter --name MyApp --output ./MyApp
cd MyApp
aspire run
```

`aspire new` has no command-line arguments for these options, and doesn't offer all of them. To set them on the command line, install the template and create the app with `dotnet new`, from the folder that contains the clone:

```shell
dotnet new install ./Sheridan.Templates/templates/aspire-azure-pulumi-starter
dotnet new aspire-azure-pulumi-starter --name MyRedisApp --output MyRedisApp --use-redis-cache
```

| Option | Values (default first) | Templates |
|---|---|---|
| `--use-redis-cache` | off | Azure, App Service, AKS, PostgreSQL, Private network, Service Bus, Cosmos DB |
| `--test-framework`, `-t` | `None`, `MSTest`, `NUnit`, `xUnit.net` | Azure, App Service, AKS, PostgreSQL, Private network, Service Bus, Cosmos DB, Multi-stack, TypeSpec, TypeSpec with Entra ID, React, AI chat |
| `--xunit-version`, with `--test-framework xUnit.net` | `v2`, `v3`, `v3mtp` | Azure, App Service, AKS, PostgreSQL, Private network, Service Bus, Cosmos DB, Multi-stack, TypeSpec, TypeSpec with Entra ID, React, AI chat |
| `--api-style` | `minimal`, `controllers` | TypeSpec, TypeSpec with Entra ID |
| `--ai-service` | `foundry`, `azure-openai` | AI chat |
| `--use-api-management` | off | TypeSpec |
| `--no-https` | off | Empty, Azure, App Service, AKS, PostgreSQL, Private network, Service Bus, Cosmos DB, Multi-stack, TypeSpec, React, AI chat |
| `--localhost-tld` | off | All |

The app's Pulumi stack is named after the app. Aspire doesn't allow two resources with one name, so when that name is also the name of a resource in the template's AppHost, such as `Orders` with the Service Bus template, the stack name gets `-app` at the end (`orders-app`). The name in `AddPulumiStack(...)` in `AppHost.cs` is the one that counts.

With the TypeSpec template, don't use `TodoItem`, the name of the model in its spec, as the app's name or as a part of a dotted name, in any casing: the generated server code then calls the model `TodoItemModel`, and the app doesn't build.

## Templates

All templates provision Azure with [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi) instead of Bicep. They target net11.0 (required by those packages) and need the Pulumi CLI to deploy. Each one's `aspire.config.json` registers a custom integration source so `aspire add` offers the packages:

```json
"integrationSources": {
  "sheridan": {
    "source": "https://api.nuget.org/v3/index.json",
    "patterns": ["Sheridan.Aspire.Pulumi", "Sheridan.Aspire.Pulumi.*"]
  }
}
```

- [`aspire-pulumi-empty`](templates/aspire-pulumi-empty): an AppHost with a Pulumi stack and an Azure Container Apps environment, and no sample app, for your own projects.
- [`aspire-azure-pulumi-starter`](templates/aspire-azure-pulumi-starter): Blazor frontend and ASP.NET Core API on Azure Container Apps, with optional Azure Managed Redis.
- [`aspire-appservice-pulumi-starter`](templates/aspire-appservice-pulumi-starter): The Azure starter on Azure App Service instead of Container Apps: a web app each for the frontend and the API, on one plan.
- [`aspire-postgres-pulumi-starter`](templates/aspire-postgres-pulumi-starter): The Azure starter with the API's data in Azure Database for PostgreSQL through EF Core, and a PostgreSQL container for local runs.
- [`aspire-servicebus-pulumi-starter`](templates/aspire-servicebus-pulumi-starter): The Azure starter with a background worker: the API sends orders through Azure Service Bus queues, the worker handles them and scales on the queue length, and the frontend shows the result. Local runs use the Service Bus emulator, with a SQL Server container.
- [`aspire-cosmos-pulumi-starter`](templates/aspire-cosmos-pulumi-starter): The Azure starter with a to-do API that keeps its data in Azure Cosmos DB, and the Cosmos DB emulator for local runs.
- [`aspire-multistack-pulumi-starter`](templates/aspire-multistack-pulumi-starter): The Azure starter split into two Pulumi stacks, the data (Azure Blob Storage, and the Azurite emulator for local runs) and the app, which can be deployed and destroyed apart.
- [`aspire-private-network-pulumi-starter`](templates/aspire-private-network-pulumi-starter): The PostgreSQL starter with the apps in a virtual network, and the database and a Key Vault behind private endpoints with public access turned off. The network is only declared when publishing or deploying.
- [`aspire-aks-pulumi-starter`](templates/aspire-aks-pulumi-starter): The same starter on Azure Kubernetes Service, with a VNet, Application Gateway for Containers and Let's Encrypt TLS. The Azure infrastructure is only declared when publishing or deploying.
- [`aspire-entra-pulumi-starter`](templates/aspire-entra-pulumi-starter): The Azure starter secured with Microsoft Entra ID; users sign in to the Blazor frontend, which calls the API with a JWT access token. Pulumi creates the Entra app registrations on deploy. Local runs start with placeholder settings; [its README](templates/aspire-entra-pulumi-starter/README.md#sign-in-locally) lists the steps to sign in locally.
- [`aspire-typespec-pulumi-starter`](templates/aspire-typespec-pulumi-starter): The Azure starter with a TypeSpec-first API. The server code is generated with [`Sheridan.Typespec.Aspnet`](https://github.com/two4suited/Sheridan.Typespec.Aspnet) (minimal APIs or controllers) and the Blazor frontend uses a generated C# client. Building needs Node.js 22 or later. With `--use-api-management`, deploying also publishes the API through Azure API Management (Consumption), with its operations imported from the spec's OpenAPI document.
- [`aspire-typespec-entra-pulumi-starter`](templates/aspire-typespec-entra-pulumi-starter): The TypeSpec starter secured with Microsoft Entra ID. The spec requires a scope on the API, users sign in to the Blazor frontend, and the generated client calls the API with their access token. Pulumi creates the Entra app registrations on deploy. Local runs start with placeholder settings; [its README](templates/aspire-typespec-entra-pulumi-starter/README.md#sign-in-locally) lists the steps to sign in locally.
- [`aspire-react-pulumi-starter`](templates/aspire-react-pulumi-starter): A React (Vite, TypeScript) frontend and an ASP.NET Core API on Azure Container Apps. The deployed frontend is a YARP container that serves the built files and forwards `/api` to the API. Needs Node.js 22.12 or later.
- [`aspire-ai-chat-pulumi-starter`](templates/aspire-ai-chat-pulumi-starter): A Blazor chat that streams answers from a model on Microsoft Foundry (or Azure OpenAI), on Azure Container Apps. Local runs start without a model; [its README](templates/aspire-ai-chat-pulumi-starter/README.md#give-local-runs-a-model) lists how to give them one, such as Foundry Local.

Every template creates a `.slnx` solution that lists the app's projects. Each app also has a [GitHub Actions workflow](shared/.github/workflows/deploy.yml) that you start by hand to run `aspire deploy`; the comments at its top list the setup.

## Shared files

Each template is a complete copy of an app, because `aspire new` fetches only that template's folder. Files that templates have in common, such as `ServiceDefaults` and most of the frontend, have a master copy in [`shared`](shared), at the same path as in a template.

- Change the file in `shared`, then run `scripts/sync-shared.sh`. It copies it into every template that has a file at that path.
- A template that needs its own version is listed in [`shared/own-files.txt`](shared/own-files.txt).
- A new template gets a shared file by copying it from `shared`.

A test fails when a copy differs.

Each `template.json` lists the names of its AppHost's resources, in the pattern of `suffixIfResourceName`. Add the name of a new resource there. The tests fail while one is missing, but only see the resources of the options they run.

## Testing

[`tests/Aspire.Templates.Tests`](tests/Aspire.Templates.Tests) verifies every template under [`templates`](templates):

- **Run:** creates an app with `aspire new --template-path` (or `dotnet new`, for the apps with a Redis cache or without HTTPS), checks that its `.slnx` solution lists every project, starts it with `aspire run`, checks that all resources reach a running and healthy state without logging errors, and opens its pages.
- **Publish:** creates apps with `dotnet new` for the options of the templates and for different names, builds them with warnings as errors, and checks the Pulumi program that `aspire publish` writes. Nothing is deployed.
- **Test projects:** runs `dotnet test` in an app for each test framework.

Prerequisites: the [Aspire CLI](https://aspire.dev/get-started/install-cli/) on the `PATH` (or set `ASPIRE_CLI_PATH`), the .NET 11 SDK, a trusted development certificate (`dotnet dev-certs https --trust`), for the TypeSpec and React templates, Node.js 22.12 or later, and, for the apps with a database, Service Bus, a storage emulator or a Redis cache, Docker. Without Docker those tests are skipped.

```shell
dotnet test --project tests/Aspire.Templates.Tests
```

`scripts/check.sh` trusts the certificate on Linux and runs the tests.

Set `ASPIRE_TEMPLATE_TESTS_STARTUP_TIMEOUT_SECONDS` to change how long resources may take to start (default: 300).

The [Tests workflow](.github/workflows/test.yml) runs them on pull requests from others; the owner runs `scripts/check.sh` before merging instead.

## Versions

There are no releases or tags: `main` is live. The `aspire new` template source in [Sheridan.Aspire.Platform](https://github.com/two4suited/Sheridan.Aspire.Platform) follows it, so a merge reaches users at once. Dependabot opens weekly pull requests for the packages of the templates and the tests. When one updates Aspire, change the version of `AspirePackagesVersion` in each `template.json` too; a test fails until both match. When one updates a [shared file](#shared-files), run `scripts/sync-shared.sh aspire-azure-pulumi-starter` to copy the change to `shared` and the other templates, or `scripts/sync-shared.sh aspire-typespec-pulumi-starter` for the files that only the TypeSpec templates have. Don't run it without the name, which would bring the old versions back.

## Documentation site

[`docs`](docs) is an Astro Starlight site, published to GitHub Pages by the [Docs workflow](.github/workflows/docs.yml) on every merge that changes it, a template or this README. The template pages come from each template's README, `template.json` and project files and from the list under [Templates](#templates), and the release notes from the git history of `templates/`. A new template also needs a place in the sidebar, in `docs/scripts/sync-templates.mjs`; the build fails without one. To look at it locally:

```shell
cd docs
npm ci
npm run dev
```

## License

[MIT](LICENSE). The templates are based on the ones in [Azure/aspire-templates](https://github.com/Azure/aspire-templates) (MIT) and include Bootstrap; see the [third-party notices](THIRD-PARTY-NOTICES.md).
