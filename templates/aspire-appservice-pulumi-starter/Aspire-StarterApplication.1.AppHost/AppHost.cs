using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

// The App Service plan the two web apps run on, with their container registry.
// The default SKU is P0V3. To change it, add for example .WithSku("B1", "Basic").
// The Aspire dashboard is left out of the deployment: see "The Aspire dashboard" in README.md before turning it on.
var env = builder.AddPulumiAzureAppServiceEnvironment("env", group)
    .WithDashboard(false);

#if UseRedisCache
// Azure Managed Redis when deployed, and a Redis container in local runs.
IResourceBuilder<RedisResource>? cacheContainer = null;
var cache = builder.AddPulumiAzureManagedRedis("cache", group)
    .RunAsContainer(container => cacheContainer = container);

#endif
var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithComputeEnvironment(env)
    .WithHttpHealthCheck("/health");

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
