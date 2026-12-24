using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;
using Sheridan.Aspire.Pulumi.Azure.Kubernetes;
using Sheridan.Aspire.Pulumi.Azure.Network;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions the Azure resources below. `aspire publish` generates the
// Pulumi program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

#if UseRedisCache
// Azure Managed Redis when deployed, and a Redis container in local runs.
IResourceBuilder<RedisResource>? cacheContainer = null;
var cache = builder.AddPulumiAzureManagedRedis("cache", group)
    .RunAsContainer(container => cacheContainer = container);

#endif
var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithHttpHealthCheck("/health");

var webfrontend = builder.AddDotnetProject("webfrontend", "../Aspire-StarterApplication.1.Web/Aspire-StarterApplication.1.Web.csproj")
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

// The Azure infrastructure below is only provisioned when publishing or deploying; local runs
// use the projects directly and need no Azure resources, Pulumi CLI, or ACME contact email.
if (!builder.ExecutionContext.IsRunMode)
{
    var vnet = builder.AddPulumiVirtualNetwork("vnet", group, "10.100.0.0/16");
    var aksSubnet = vnet.AddSubnet("aks-nodes", "10.100.0.0/22");
    var albSubnet = vnet.AddSubnet("alb-public", "10.100.4.0/24");

    var nodeVmSize = builder.Configuration["Azure:AKS:VmSize"]
        ?? throw new InvalidOperationException("Azure:AKS:VmSize must specify an AKS node VM size.");
    var aks = builder.AddPulumiKubernetes("aks", group)
        .WithSubnet(aksSubnet)
        .WithSystemNodePool(nodeVmSize);
    aks.AddNodePool("workload", nodeVmSize, minCount: 1, maxCount: 3);

    var publicLb = aks.AddLoadBalancer("public", albSubnet);

#if HasHttpsProfile
    // The gateway also listens on port 80. With the HTTPS port known, the frontend redirects requests made over plain HTTP.
    webfrontend.WithEnvironment("HTTPS_PORT", "443");

#endif

    var acmeEmail = builder.AddParameter("acme-email");
    var acmeServer = builder.Configuration["Parameters:acme-server"]
        ?? throw new InvalidOperationException("Parameters:acme-server must specify an ACME server URL.");
    var certManager = aks.AddCertManager("cert-manager");
    var letsencrypt = certManager.AddIssuer("letsencrypt-prod")
        .WithAcmeServer(acmeServer, acmeEmail)
        .WithHttp01Solver();

    // cert-manager only requests a certificate for a hostname. README.md has the steps for DNS and the first certificate.
    var hostname = builder.AddParameter("hostname");

    aks.AddGateway("web")
        .WithLoadBalancer(publicLb)
        .WithHostname(hostname)
        .WithRoute("/", webfrontend.GetEndpoint("http"))
        .WithTls(letsencrypt);
}

builder.Build().Run();
