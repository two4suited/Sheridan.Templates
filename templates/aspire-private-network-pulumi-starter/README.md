# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core weather API that stores its data in PostgreSQL through Entity Framework Core, with service discovery, health checks and OpenTelemetry, orchestrated by Aspire. Deployed, the apps run on Azure Container Apps in a virtual network, and the database and a Key Vault are only reachable from inside it, through private endpoints. It is all provisioned with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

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

Local runs need no Azure account. PostgreSQL runs in a container, and starts empty each time: the API creates the tables and adds sample data. There is no virtual network or Key Vault in a local run.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

Some Azure names, such as those of the Key Vault, the database server, the cache and the container registry, are shared by all of Azure, and here they are built from the stack name. If one is taken, the deploy fails: add `.WithUniqueNames("<something of yours>")` to `AddPulumiStack(...)` before the first deploy. Changing it later replaces those resources ([naming](https://brianpsheridan.com/Sheridan.Aspire.Pulumi/concepts/naming/)).

`aspire destroy` takes a while: deleting the Container Apps environment in the network can take about 30 minutes. It can also fail once with `CannotDeleteResource` on a private DNS zone, right after the zone's link to the network is deleted ([Sheridan.Aspire.Pulumi#561](https://github.com/two4suited/Sheridan.Aspire.Pulumi/issues/561)). Run `aspire destroy` again.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the Container Apps environment, the PostgreSQL server and its database, the two services and, if you chose it, Azure Managed Redis. The network, the Key Vault and the private endpoints are declared only when publishing or deploying.

## The network

| Part | What it is for |
| --- | --- |
| Virtual network `10.0.0.0/16` | Holds the two subnets. |
| Subnet `apps-subnet` (`10.0.0.0/23`) | Delegated to the Container Apps environment, so the apps' traffic starts in the network. |
| Subnet `endpoints-subnet` (`10.0.2.0/24`) | Holds the private endpoints of the database, the vault and, if you chose it, the cache. |
| Private DNS zones | Make the usual host names of those resources resolve to the private addresses inside the network. |

The frontend is still reachable from the internet, and the API only from inside the environment. The database, the vault and the cache have public network access turned off, so you can't reach them from your machine either: `psql`, the Azure portal's secret list and `az keyvault secret` need a connection into the network, such as a VPN or a virtual machine in it.

To put another Azure resource behind a private endpoint, add it inside the `if (!builder.ExecutionContext.IsRunMode)` block, or pass the one you already have to `endpointsSubnet.AddPrivateEndpoint(...)`. The [network package](https://github.com/two4suited/Sheridan.Aspire.Pulumi/tree/main/src/Sheridan.Aspire.Pulumi.Azure.Network#private-endpoint-targets) lists what it accepts.

A Container Apps environment can't be moved to another subnet, so before the first deploy, pick address ranges that don't overlap the networks you want to connect.

## The database

The server is an Azure Database for PostgreSQL flexible server (`Standard_B1ms`, 32 GB, 7 days of backups). It only accepts Microsoft Entra sign-in: the API signs in with the managed identity of the Container Apps environment, which is made an administrator of the server, so there is no password. Every project that runs in the environment has that identity. There is no firewall rule: the server is only reachable through its private endpoint.

To use a password instead, pass it as a parameter in `AppHost.cs`:

```csharp
var password = builder.AddParameter("pg-password", secret: true);
var postgres = builder.AddPulumiPostgreSQL("postgres", group)
    .WithPasswordAuthentication(password: password)
    .RunAsContainer();
```

Set the value with the `Parameters__pg_password` environment variable before you deploy (user secrets are not read when deploying); a value set with `pulumi config set` is lost. In this mode the connection strings are also kept in a second Key Vault, which the deployment creates and which has no private endpoint.

### Change the model

The API applies new migrations when it starts, locally and deployed. To add one, change the classes in `Aspire-StarterApplication.1.ApiService/Data`, then:

```shell
dotnet tool install --global dotnet-ef
dotnet ef migrations add <name> --project Aspire-StarterApplication.1.ApiService --output-dir Data/Migrations
```

A deploy can leave the previous version of the API running next to the new one for a moment, so a migration should not break the version before it.

## The Key Vault

When the API starts in Azure, it reads the secrets of the vault into its configuration. The vault starts empty. To add a secret, declare it in the publish-only block of `AppHost.cs`; the deployment writes it, which works although the vault is closed to the internet:

```csharp
vault.AddSecret("Weather--ApiKey", builder.AddParameter("weather-api-key", secret: true));
```

The API then has it as `builder.Configuration["Weather:ApiKey"]`. Give the value with the `Parameters__weather_api_key` environment variable or the prompt of `aspire deploy`.

The API reads the vault only when it starts, and a deploy that changes nothing but a secret's value doesn't restart it. Restart its active revision yourself:

```shell
az containerapp revision list --name apiservice --resource-group <stack name>-shared-<environment> --query "[?properties.active].name" --output tsv
az containerapp revision restart --name apiservice --resource-group <stack name>-shared-<environment> --revision <revision name>
```

The apps of the environment share one managed identity, and it is that identity that may read the vault. The API is the only app that is given the vault, but the frontend, which is open to the internet, can read every secret in it too if someone gets to run code there.

Pulumi deletes a secret through the vault itself, which the closed vault refuses with 403 ([Sheridan.Aspire.Pulumi#573](https://github.com/two4suited/Sheridan.Aspire.Pulumi/issues/573)). The `ConfigureInfrastructure` call in `AppHost.cs` marks the secrets as deleted with the vault, so `aspire destroy` works. It doesn't help while the vault stays: removing or renaming an `AddSecret` still fails with 403 on a later deploy, so keep the declaration once it is deployed.

Azure keeps a deleted Key Vault for some time and holds on to its name. After `aspire destroy`, purge the vault (`az keyvault purge --name <vault name>`) before you deploy the same environment again.

## Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Before production

- The frontend is open to the internet, with no web application firewall in front of it, and outbound traffic from the apps is not restricted.
- The container registry, the Log Analytics workspace and the Pulumi state are not in the network.
- There are no network security groups on the subnets.
- There is no standby server, and backups are not geo-redundant.
- The API has no authentication. Only the frontend is reachable from outside.
- The frontend and the API share one identity, so the frontend can read the vault's secrets and sign in to the database. Give the API an identity of its own if that matters.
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
