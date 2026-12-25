# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core weather API on Azure Container Apps, with the data in a Pulumi stack of its own, orchestrated by Aspire and deployed with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi). The API stores the day's forecast in Azure Blob Storage and reads it back from there.

`<stack name>` below is the name of the app stack, the one `AddPulumiStack(...)` gives `appStack` in the AppHost's `AppHost.cs`. The data stack is `<stack name>-data`.

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- Docker or Podman running, for the local Azurite storage emulator
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account or Pulumi CLI. Blob Storage is the Azurite emulator in a container, and starts empty each time.

## The two stacks

| Stack | Resources |
|---|---|
| `<stack name>-data` | A resource group, the storage account and its `forecasts` container |
| `<stack name>` | A resource group, the Container Apps environment (with its registry, identity and logs), the frontend, the API, and the API's role on the storage account |

`aspire publish` writes a Pulumi program for each, without deploying (it needs no Pulumi CLI or Azure account). Each stack has its own Pulumi state, and its own ESC environment in Pulumi Cloud.

The app stack depends on the data stack: `DependsOnStack` in `AppHost.cs` says so, and the API's reference to the storage would be enough to order them. It reads the storage account's ID through a Pulumi `StackReference`, and its endpoint as a stack output while deploying.

## Deploy

```shell
aspire deploy
```

This deploys the data stack and then the app stack. Deploying creates billable Azure resources.

Each stack can also be deployed by the name of its pipeline step:

```shell
aspire do pulumi-deploy-<stack name>-data   # the data stack alone
aspire do pulumi-deploy-<stack name>        # the data stack, then the app stack
```

The app stack's step deploys the data stack first, because it needs what is there.

The names of the storage account (in the data stack) and of the container registry (in the app stack) are shared by all of Azure. If a deployment fails because a name is taken, add a value of your own to them in `AppHost.cs`, on both stacks. Do it before the first successful deploy, because changing it later replaces those resources, and replacing the storage account loses its data:

```csharp
var dataStack = builder.AddPulumiStack("<stack name>-data").WithUniqueNames("<yours>");
var appStack = builder.AddPulumiStack("<stack name>")
    .WithUniqueNames("<yours>")
    .DependsOnStack(dataStack);
```

## Destroy

```shell
aspire destroy
```

This destroys the app stack and then the data stack. To remove the app and keep the data:

```shell
aspire do pulumi-destroy-<stack name>
```

`aspire deploy` puts the app back. Don't destroy the data stack on its own while the app stack is deployed (`aspire do pulumi-destroy-<stack name>-data` doesn't destroy the app stack first): the app would lose its storage, and the app stack's state would still list the role assignment that went with it.

## What can cross a stack

With more than one stack, every resource has to call `.WithPulumiStack(...)`. A resource group is in one stack too, so each stack has its own.

| Works across stacks | Has to be in one stack |
|---|---|
| Connection strings and other settings an app gets from a resource (`WithReference`) | An identity and the apps that run with it |
| A role for the Container Apps environment's identity on storage, Key Vault, Cosmos DB and the like, assigned in the environment's stack | An Entra ID app registration and the apps and registrations that use it |
| A delegated subnet for the environment, in a network stack | Anything else that reads another stack's resources, such as Azure SQL database users or a Front Door origin |

`aspire publish` fails and names the resources when something can't cross. Both stacks must be in the same Azure subscription, and use the same Pulumi backend, and the same organization if you set one.

## Open the deployed app

`<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-apprg-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com). The weather page can fail for a few minutes after the first deploy, until the API's role on the storage account has taken effect.

## Before production

- The storage account only accepts Microsoft Entra sign-in, but it can be reached from any network. Use a private endpoint to close it.
- Nothing stops `aspire destroy` from deleting the data. Put a `CanNotDelete` lock on the data stack's resource group. The API's role assignment is on the storage account, so the lock also stops it from being removed: remove the lock before you destroy the app stack, or redeploy it with a change that replaces the role assignment, and put the lock back afterwards. Blob soft delete is no substitute: it can bring back deleted blobs and containers, but does not stop the storage account from being deleted.
- Every project in the Container Apps environment has the identity that can read and write the blobs.
- The API has no authentication. Only the frontend is reachable from outside.

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab, which deploys both stacks. The comments at the top of the file list what to set up first:
an identity that GitHub signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It
expects the app in the root of the repository.

## Change the region

Resources are created in `eastus`. To use another region, set it on both stacks in `AppHost.cs`, before the first deploy:

```csharp
var dataStack = builder.AddPulumiStack("<stack name>-data").WithConfig("location", "westeurope");
var appStack = builder.AddPulumiStack("<stack name>")
    .WithConfig("location", "westeurope")
    .DependsOnStack(dataStack);
```

Keep the stack names that are already there. They apply to every environment you deploy, and changing the region of a deployed stack replaces its resources.
