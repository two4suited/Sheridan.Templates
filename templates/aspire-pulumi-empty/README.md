# Aspire-StarterApplication.1

An [Aspire](https://aspire.dev) AppHost with a Pulumi stack and an Azure Container Apps environment, deployed through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi). There is no sample app: add your own projects.

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Until you add a project, the dashboard lists no resources. Local runs need no Azure account.

## Add the first project

From the app's folder, this adds an ASP.NET Core API:

```shell
dotnet new web --framework net11.0 --output Aspire-StarterApplication.1.Api
dotnet reference add Aspire-StarterApplication.1.ServiceDefaults/Aspire-StarterApplication.1.ServiceDefaults.csproj --project Aspire-StarterApplication.1.Api
dotnet solution add Aspire-StarterApplication.1.Api
```

In its `Program.cs`, call the service defaults, which add telemetry, health checks, resilience and service discovery:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapGet("/", () => "Hello World!");
app.Run();
```

Then uncomment the `AddDotnetProject` lines in the AppHost's `AppHost.cs`. `.WithExternalHttpEndpoints()` makes the project reachable from the internet: leave it out for a service that only your other projects call.

To add Azure resources, `aspire add` lists the `Sheridan.Aspire.Pulumi` packages.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

A project with external HTTP endpoints gets a public address. This prints its host name, where `<stack name>` is the name in `AddPulumiStack(...)`, `<environment>` is `production` unless you passed `--environment`, and `<name>` is the first argument of `AddDotnetProject`:

```shell
az containerapp show --name <name> --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab. The comments at the top of the file list what to set up first: an identity that GitHub
signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It expects the app in the
root of the repository.

## Change the region

Resources are created in `eastus`. To use another region, set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "westeurope");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.

## Before production

Anything with external HTTP endpoints is open to everyone until you add authentication. The health endpoints of the service defaults are only mapped in the Development environment.
