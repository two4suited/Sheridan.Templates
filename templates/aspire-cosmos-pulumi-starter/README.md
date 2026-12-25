# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core to-do API that stores its data in Azure Cosmos DB, with service discovery, health checks and OpenTelemetry, orchestrated by Aspire and deployed to Azure Container Apps and Azure Cosmos DB with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- Docker or Podman running, for the local Cosmos DB emulator
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account. Cosmos DB runs as the [emulator](https://learn.microsoft.com/azure/cosmos-db/emulator-linux) in a container, and starts empty each time: the AppHost creates the database and container, and the API adds the sample to-dos. The first run downloads the emulator image (about 400 MB, 1.6 GB on disk), which can take a few minutes.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the Container Apps environment, the Cosmos DB account with its database and container, the two services and, if you chose it, Azure Managed Redis.

## The database

The account is a serverless Azure Cosmos DB for NoSQL account with the database `appdb` and the container `items`, partitioned by `/id`. Key authentication is turned off: the API signs in with the managed identity of the Container Apps environment, which gets the *Cosmos DB Built-in Data Contributor* role on the account. Every project that runs in the environment has that identity.

The API gets the container from [`Aspire.Microsoft.Azure.Cosmos`](https://www.nuget.org/packages/Aspire.Microsoft.Azure.Cosmos) with `AddAzureCosmosContainer("todoitems")` (`todoitems` is the name of the container's resource in `AppHost.cs`), which takes the emulator's connection string in local runs and the account's address on Azure.

To look at the data in local runs, add the emulator's Data Explorer in `AppHost.cs`; the dashboard then links to it:

```csharp
    .RunAsEmulator(emulator => emulator.WithDataExplorer());
```

To keep the data between runs, also call `emulator.WithDataVolume()` there.

The role of the API only covers data. To add a database or container, declare it in `AppHost.cs`; the app cannot create one itself.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Before production

- The account accepts connections from any network; they still need to sign in. Use a private endpoint to close it.
- The account is in one region, with the default backup policy. Serverless has limits on throughput and storage.
- Every to-do is in a partition of its own, so listing them reads all partitions. Choose a partition key that fits your queries before you have much data.
- The API adds the sample to-dos when it starts, and starts without them if the database turns it away. Remove `SampleData` from its `Program.cs`.
- The API has no authentication. Only the frontend is reachable from outside.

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
