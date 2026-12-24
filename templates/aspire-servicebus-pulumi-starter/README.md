# Aspire-StarterApplication.1

A Blazor frontend, an ASP.NET Core API and a background worker that talk through Azure Service Bus, with service discovery, health checks and OpenTelemetry, orchestrated by Aspire and deployed to Azure Container Apps and Azure Service Bus with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- Docker or Podman running, with a few GB of memory to spare: the Service Bus emulator runs as two containers, the emulator and the SQL Server it stores its state in
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account. The first run downloads the two images, and SQL Server takes a while to start; the API and the worker wait for the queues. Queued messages are lost when you stop the app.

On a Mac with Apple silicon, the SQL Server image needs Docker Desktop's "Use Rosetta for x86_64/amd64 emulation" setting.

## How an order travels

1. The **Orders** page sends the order to the API (`POST /orders`).
2. The API puts it on the `orders` queue and lists it as queued.
3. The worker (`OrderWorker.cs`) takes it, does its work and puts an answer on the `processed-orders` queue.
4. The API reads the answer and lists the order as processed, and the page shows it.

A message can be delivered more than once, so what the worker does should be safe to repeat. A message that keeps failing is moved to the queue's dead-letter queue.

The API keeps the last 20 orders in memory. They are gone when it restarts.

## Deploy

```shell
aspire deploy
```

The Service Bus namespace's name has to be unique in all of Azure (so does the Redis cache's). Before your first deploy, add something of your own to the stack in `AppHost.cs`, and keep the stack name that's already there:

```csharp
builder.AddPulumiStack("<your stack name>").WithUniqueNames("<something of yours>");
```

Adding or changing it after a deploy replaces those resources.

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the Container Apps environment, the Service Bus namespace (Standard) and its two queues, the three services and, if you chose it, Azure Managed Redis.

The namespace has no access keys: the API and the worker sign in with the managed identity of the Container Apps environment, which gets the *Azure Service Bus Data Owner* role on the namespace.

### Scaling the worker

The worker runs no replicas while the `orders` queue is empty, so the first order after a quiet spell waits for one to start. It gets a replica for every five waiting messages, up to five. Change `WithPulumiContainerAppScale` and `WithPulumiCustomScaleRule` in `AppHost.cs`; with `minReplicas: 1` a worker is always running. This has no effect in local runs.

Keep the API at one replica, which is the default, as long as it holds the orders in memory.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Before production

- Neither the frontend nor the API has authentication, so anyone who can reach the frontend can send orders.
- Store orders in a database, not in the API's memory.
- Nothing watches the dead-letter queues.
- The apps share one identity that owns the namespace. To give each app only the roles it needs, such as *Data Sender* or *Data Receiver*, give the apps identities of their own first: roles on a shared identity apply to every app that uses it. The scale rule needs *Data Owner*.
- The namespace accepts connections from any network.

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
