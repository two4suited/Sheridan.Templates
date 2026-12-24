using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;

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

builder.Build().Run();
