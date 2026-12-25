# Aspire-StarterApplication.1

A Blazor chat that streams answers from a model, using [`Microsoft.Extensions.AI`](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) and the Aspire OpenAI client integration, orchestrated by Aspire. It is deployed to Azure Container Apps, with the model, with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription with quota for the model, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account. They also create no model, so the app starts and its page says that none is configured.

## Give local runs a model

The AppHost passes its connection string `chat` to the frontend. Set it as a user secret, and start the app again:

```shell
dotnet user-secrets set ConnectionStrings:chat "<connection string>" --project Aspire-StarterApplication.1.AppHost
```

### Foundry Local

[Foundry Local](https://learn.microsoft.com/azure/ai-foundry/foundry-local/get-started) runs a model on your machine, with no Azure account. Install it, download and start a model as its documentation describes, and take the address of the service and the ID of the model from what it prints:

```text
Endpoint=http://localhost:<port>/v1/;Key=unused;Model=<model ID>
```

Any other service with the OpenAI chat completions API works the same way, with its own key.

### A model deployed to Azure

Either deploy this app once (below) and use its model, or any deployment you have in Foundry or Azure OpenAI:

```text
Endpoint=https://<account>.openai.azure.com/;Deployment=<deployment name>
```

The app signs in as you (`az login`), because the deployed accounts have no keys. Your account needs the role *Cognitive Services OpenAI User* on the account:

```shell
az role assignment create --role "Cognitive Services OpenAI User" --assignee <your user name> --scope <resource ID of the account>
```

The deployment made by `aspire deploy` is named `chat`, and its account is `<stack name>-chat-account-<environment>`, unless the name is too long and was shortened.

## Deploy

```shell
aspire deploy
```

> [!WARNING]
> **The deployed app has no sign-in.** Anyone with its address can use the model, and you pay for it. Before you share the address, add authentication or make the app's ingress internal, and set a budget alert.

Deploying creates billable Azure resources, and **every answer costs money**: the model is billed per token. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the Container Apps environment, the frontend, and the account with its model deployment (Microsoft Foundry, or Azure OpenAI if you chose it). The app's managed identity is allowed to call the model, and the account accepts no keys.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`.

### Logs

The frontend logs why the model did not answer. This follows its console output:

```shell
az containerapp logs show --name webfrontend --resource-group <stack name>-shared-<environment> --follow
```

Older logs are in the Log Analytics workspace of the same resource group, in the table `ContainerAppConsoleLogs_CL`.

### The account's name is taken

The account's endpoint, `https://<name>.openai.azure.com/`, has to be unique across all of Azure, and its name comes from the stack name. If someone else has it, add something of your own to the stack in `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithUniqueNames("<something of yours>");
```

Or name the endpoint yourself, on the `chat-account` resource:

```csharp
builder.AddPulumiFoundry("chat-account", group) // or AddPulumiOpenAI
    .WithAzureName(AzureNameKind.CognitiveServicesSubdomain, "<a name of yours>")
    .AddDeployment(...) // as before
```

### Deploy again after `aspire destroy`

Azure keeps a deleted account for 48 hours, and its name can't be used for a new one until it is purged. Purging needs a role such as *Contributor* on the subscription, and the account can't be recovered afterwards:

```shell
az cognitiveservices account list-deleted
az cognitiveservices account purge --name <account> --resource-group <stack name>-shared-<environment> --location <region>
```

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab. The comments at the top of the file list what to set up first: an identity that GitHub
signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It expects the app in the
root of the repository.

## Change the model

The model's name, version and capacity are in one place, in the AppHost's `AppHost.cs`. A capacity of 1 allows 1,000 tokens a minute with a `GlobalStandard` deployment. Models are retired, and what a region offers and your quota allows differs, so check the [list of models](https://learn.microsoft.com/azure/ai-foundry/foundry-models/concepts/models-sold-directly-by-azure) if the deployment fails.

## Change the region

Resources are created in `eastus`. To use another region, choose one that offers the model ([region availability](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure-region-availability)), and set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "eastus2");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.

## Before production

- **The deployed app has no sign-in** (see [Deploy](#deploy)).
- There is no rate limit per visitor, and no content filtering of your own. `Home.razor` limits one question to 4,000 characters, an answer to 1,000 tokens, and the earlier conversation sent with a question to 12,000 characters.
- A conversation lives in the memory of one browser tab. Nothing is stored.
- The app runs one replica. Blazor Server needs sticky sessions before it can run more.
- The model can't look things up in your data: there is no vector store.
