using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

var env = builder.AddPulumiAzureContainerAppEnvironment("env", group);

var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithComputeEnvironment(env)
    .WithHttpHealthCheck("/health");

// Local runs use the Vite dev server, which forwards /api to the API (see frontend/vite.config.ts). When
// deployed, the built files are served by a YARP container that forwards /api the same way, so the browser
// only ever talks to the frontend and the API stays internal.
// Not named "frontend": an app of that name would give its Pulumi stack the same resource name.
builder.AddViteApp("webfrontend", "../frontend")
    .WithComputeEnvironment(env)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/")
    .WithReference(apiService)
    .WaitFor(apiService)
    .PublishAsStaticWebsite("/api", apiService);

builder.Build().Run();
