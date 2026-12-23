using Sheridan.Aspire.Pulumi;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// Deployed projects run in this Azure Container Apps environment. Local runs don't use it.
var env = builder.AddPulumiAzureContainerAppEnvironment("env");

// Add your projects here. Paths are relative to the AppHost's folder. For example:
//
// var api = builder.AddDotnetProject("api", "../Aspire-StarterApplication.1.Api/Aspire-StarterApplication.1.Api.csproj")
//     .WithComputeEnvironment(env)
//     .WithExternalHttpEndpoints()
//     .WithHttpHealthCheck("/health");

builder.Build().Run();
