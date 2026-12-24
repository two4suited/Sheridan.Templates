# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core weather API that stores its data in PostgreSQL through Entity Framework Core, with service discovery, health checks and OpenTelemetry, orchestrated by Aspire and deployed to Azure Container Apps and Azure Database for PostgreSQL with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- Docker or Podman running, for the local PostgreSQL container
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account. PostgreSQL runs in a container, and starts empty each time: the API creates the tables and adds sample data.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the Container Apps environment, the PostgreSQL server and its database, the two services and, if you chose it, Azure Managed Redis.

## The database

The server is an Azure Database for PostgreSQL flexible server (`Standard_B1ms`, 32 GB, 7 days of backups). It only accepts Microsoft Entra sign-in: the API signs in with the managed identity of the Container Apps environment, which is made an administrator of the server, so there is no password. Every project that runs in the environment has that identity.

To use a password instead, pass it as a parameter in `AppHost.cs`:

```csharp
var password = builder.AddParameter("pg-password", secret: true);
var postgres = builder.AddPulumiPostgreSQL("postgres", group)
    .WithPasswordAuthentication(password: password)
    .RunAsContainer();
```

Set the value with the `Parameters__pg_password` environment variable or in the AppHost's user secrets before you deploy; a value set with `pulumi config set` is lost. In this mode the connection strings are also kept in a Key Vault, which the deployment creates.

### Change the model

The API applies new migrations when it starts, locally and deployed. To add one, change the classes in `Aspire-StarterApplication.1.ApiService/Data`, then:

```shell
dotnet tool install --global dotnet-ef
dotnet ef migrations add <name> --project Aspire-StarterApplication.1.ApiService --output-dir Data/Migrations
```

A deploy can leave the previous version of the API running next to the new one for a moment, so a migration should not break the version before it.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Before production

- The server's firewall allows connections from any Azure service, including those of other subscriptions; they still need to sign in. Use a virtual network to close it.
- There is no standby server, and backups are not geo-redundant.
- The API has no authentication. Only the frontend is reachable from outside.
- The API identity is a server administrator. Give the app a database role with fewer rights if it should not change the schema.
- Running migrations at startup is simple. With many replicas or slow migrations, apply them as a separate step.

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
