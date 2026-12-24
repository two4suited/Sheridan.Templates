using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

// Deployed projects run in this Azure Container Apps environment. Local runs don't use it.
var env = builder.AddPulumiAzureContainerAppEnvironment("env", group);

// Add your projects here. Paths are relative to the AppHost's folder. For example:
//
// var api = builder.AddDotnetProject("api", "../Aspire-StarterApplication.1.Api/Aspire-StarterApplication.1.Api.csproj")
//     .WithComputeEnvironment(env)
//     .WithExternalHttpEndpoints()
//     .WithHttpHealthCheck("/health");

builder.Build().Run();
