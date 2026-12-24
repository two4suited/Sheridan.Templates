using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;
using Sheridan.Aspire.Pulumi.Azure.ServiceBus;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

var env = builder.AddPulumiAzureContainerAppEnvironment("env", group);

// Azure Service Bus when deployed, and the Service Bus emulator (with its SQL Server container) in local runs. The
// deployed apps sign in with their managed identity, so there is no connection string with a key.
var messaging = builder.AddPulumiServiceBus("messaging", group)
    .RunAsEmulator();

// The API sends each order to "orders", and the worker answers on "processed-orders".
var orders = messaging.AddServiceBusQueue("orders");
messaging.AddServiceBusQueue("processed-orders");

#if UseRedisCache
// Azure Managed Redis when deployed, and a Redis container in local runs.
IResourceBuilder<RedisResource>? cacheContainer = null;
var cache = builder.AddPulumiAzureManagedRedis("cache", group)
    .RunAsContainer(container => cacheContainer = container);

#endif
var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithComputeEnvironment(env)
    .WithHttpHealthCheck("/health")
    .WithReference(messaging);

// The worker has no endpoints. Deployed, it runs no replicas while the "orders" queue is empty, and one for every
// five waiting orders, up to five.
builder.AddDotnetProject("worker", "../Aspire-StarterApplication.1.Worker/Aspire-StarterApplication.1.Worker.csproj")
    .WithComputeEnvironment(env)
    .WithReference(messaging)
    .WithPulumiContainerAppScale(minReplicas: 0, maxReplicas: 5)
    .WithPulumiCustomScaleRule("orders-queue", "azure-servicebus", new Dictionary<string, string>
    {
        ["queueName"] = orders.Resource.QueueName,
        // The name Azure gives the namespace, which Pulumi fills in when it deploys.
        ["namespace"] = $"${{{messaging.Resource.Name}.name}}",
        ["messageCount"] = "5",
    }, useEnvironmentIdentity: true);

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
