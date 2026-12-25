using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;
using Sheridan.Aspire.Pulumi.Azure.KeyVault;
using Sheridan.Aspire.Pulumi.Azure.Network;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

var env = builder.AddPulumiAzureContainerAppEnvironment("env", group);

// Azure Database for PostgreSQL when deployed, and a PostgreSQL container in local runs. The deployed API signs in
// with its managed identity, so there is no password.
var postgres = builder.AddPulumiPostgreSQL("postgres", group)
    .RunAsContainer();
var database = postgres.AddDatabase("appdb");

#if UseRedisCache
// Azure Managed Redis when deployed, and a Redis container in local runs.
IResourceBuilder<RedisResource>? cacheContainer = null;
var cache = builder.AddPulumiAzureManagedRedis("cache", group)
    .RunAsContainer(container => cacheContainer = container);

#endif
var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithComputeEnvironment(env)
    .WithHttpHealthCheck("/health")
    .WithReference(database)
    .WaitFor(database);

var webfrontend = builder.AddDotnetProject("webfrontend", "../Aspire-StarterApplication.1.Web/Aspire-StarterApplication.1.Web.csproj")
    .WithComputeEnvironment(env)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
#if UseRedisCache
    .WithReference(cache)
#endif
    .WithReference(apiService)
    .WaitFor(apiService);

#if UseRedisCache
// Local runs wait for the container: the cache resource itself doesn't report when it is ready.
if (cacheContainer is not null)
{
    webfrontend.WaitFor(cacheContainer);
}
#endif

// The network below is only declared when publishing or deploying; local runs are those of an app without it.
if (!builder.ExecutionContext.IsRunMode)
{
    var vnet = builder.AddPulumiVirtualNetwork("app-network", group, "10.0.0.0/16");
    var appsSubnet = vnet.AddSubnet("apps-subnet", "10.0.0.0/23");
    var endpointsSubnet = vnet.AddSubnet("endpoints-subnet", "10.0.2.0/24");

    // The apps leave through this subnet, which is how they reach the private endpoints below.
    env.WithDelegatedSubnet(appsSubnet);

    // Settings and secrets for the API, which reads them when it starts.
    var vault = builder.AddPulumiAzureKeyVault("app-secrets", group);
    // Lets `aspire destroy` remove secrets added with vault.AddSecret: they go with the vault instead of being
    // deleted one by one, which the closed vault doesn't allow (two4suited/Sheridan.Aspire.Pulumi#573).
    vault.ConfigureInfrastructure(infra =>
    {
        foreach (var secret in infra.Secrets)
        {
            secret.SetOption("deletedWith", infra.KeyVaultService.Ref());
        }
    });
    apiService
        .WithRoleAssignments(vault, AzureKeyVaultRole.KeyVaultSecretsUser)
        .WithReference(vault);

    // A private endpoint gives the resource an address in the network and turns its public network access off.
    endpointsSubnet.AddPrivateEndpoint(postgres);
    endpointsSubnet.AddPrivateEndpoint(vault);
#if UseRedisCache
    endpointsSubnet.AddPrivateEndpoint(cache);
#endif
}

builder.Build().Run();
