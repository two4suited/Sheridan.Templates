# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core weather API with service discovery, health checks and OpenTelemetry, orchestrated by Aspire and deployed to Azure App Service with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- If you created the app with a Redis cache: Docker or Podman running, for local runs
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the App Service environment, the two services and, if you chose it, Azure Managed Redis. The App Service environment is:

- an App Service plan (Linux), which the sites below share
- a web app for the frontend and one for the API
- a container registry, and the managed identities the sites use

The frontend calls the API at `https://<API site>.azurewebsites.net`. A deployed app has no Aspire dashboard; [see below](#the-aspire-dashboard).

`aspire publish` and `aspire deploy` warn that the entrypoint and command-line arguments of `apiservice` and `webfrontend` are ignored. The warning is harmless here: neither project sets any ([package issue](https://github.com/two4suited/Sheridan.Aspire.Pulumi/issues/543)).

### Before the first deploy

Web app and container registry names have to be unique in all of Azure, and they are made from the stack's name, so someone else may already have yours. Add something of your own to them in `AppHost.cs`:

```csharp
builder.AddPulumiStack("<your stack name>").WithUniqueNames("<your company or user name>");
```

Keep the stack name that's already there. This adds a short hash of the value to those names. Do it before the first deploy: adding or changing it later replaces the resources.

If the deploy fails because the subscription has no quota for App Service plans of this size in the region, request the quota in the Azure portal, or pick another [region](#change-the-region) or [size](#cost-and-size). Run `aspire destroy` before you change the region or size and deploy again.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This lists the web apps and their host names:

```shell
az webapp list --resource-group <stack name>-shared-<environment> --query "[].{name:name, host:defaultHostName}" --output table
```

Open the frontend's with `https://`.

## Cost and size

The plan is `P0V3` (Premium v3: 1 vCPU, 4 GB), which costs about $57 a month in East US for as long as it exists, whether or not anyone visits. Billed on top are the container registry (Basic SKU) and, if you chose it, Azure Managed Redis (`Balanced_B0` SKU). Check the [current prices](https://azure.microsoft.com/pricing/details/app-service/linux/), and run `aspire destroy` when you're done.

To use another size, add `WithSku` to the environment in `AppHost.cs`, for example Basic `B1` at about $13 a month:

```csharp
var env = builder.AddPulumiAzureAppServiceEnvironment("env", group)
    .WithSku("B1", "Basic")
    .WithDashboard(false);
```

The sites share the plan's memory, so a small size may not be enough.

## The Aspire dashboard

The template sets `.WithDashboard(false)` on the environment, because with `Sheridan.Aspire.Pulumi` 4.0.1 the deployed dashboard probably shows no telemetry: it is missing parts of what the official Aspire integration sets up ([issue 590](https://github.com/two4suited/Sheridan.Aspire.Pulumi/issues/590)). This has not been tried in Azure. Each web app's **Log stream** page in the Azure portal is another way to read its logs.

If you remove `.WithDashboard(false)` to try it, **check at once who can open it**. The dashboard's own sign-in is turned off, so only App Service stands between it and the internet. If that lets a visitor in, anyone with the address can read your app's logs, traces and configuration, which can hold secrets. Open the dashboard's address in a private window: you should be asked to sign in. If you aren't, put `.WithDashboard(false)` back and deploy again.

## Not ready for production

- **The API is public.** It has its own `azurewebsites.net` address and no authentication, so anyone who finds it can call it.
- **No dashboard in Azure.** Nothing collects the app's traces and metrics when it is deployed ([see above](#the-aspire-dashboard)).
- **One instance of each service.** The sites run one instance each, and adding instances to the plan doesn't add more. `WithReplicas` is ignored.
- **Keys are lost on restart.** The frontend keeps its ASP.NET Core data protection keys inside its container, so after a restart or a new deploy, open pages have to be reloaded.
- **No health checks in Azure.** The `/health` and `/alive` endpoints are only mapped in development, and App Service is not given a health check path.
- App Service ignores the arguments and entrypoint that an AppHost sets on a container (`WithArgs`, `WithEntrypoint`). This matters if you add containers that rely on them.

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

Keep the stack name that's already there, and `WithUniqueNames` if you added it. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.
