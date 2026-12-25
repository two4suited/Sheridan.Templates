using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;
using Sheridan.Aspire.Pulumi.Azure.Storage;

var builder = DistributedApplication.CreateBuilder(args);

// Two Pulumi stacks, so that the data can be deployed and destroyed apart from the app. `aspire publish` writes a
// Pulumi program for each; `aspire deploy` runs `pulumi up` on the data stack first, then on the app stack.
// With more than one stack, every resource has to say which one it is in, with WithPulumiStack.
var dataStack = builder.AddPulumiStack("PulumiStackName-data");
var appStack = builder.AddPulumiStack("PulumiStackName")
    .DependsOnStack(dataStack);

// Each stack has a resource group of its own.
// The app and its stack are named alike, and resource names must be unique: hence names an app is unlikely to have.
var dataGroup = builder.AddPulumiAzureResourceGroup("datarg").WithPulumiStack(dataStack);
var appGroup = builder.AddPulumiAzureResourceGroup("apprg").WithPulumiStack(appStack);

// Azure Blob Storage when deployed, and the Azurite emulator in local runs.
var storage = builder.AddPulumiStorage("forecaststore", dataGroup)
    .RunAsEmulator()
    .WithPulumiStack(dataStack);
var forecasts = storage.AddBlobs("forecastblobs").AddBlobContainer("forecastcontainer", "forecasts");

var env = builder.AddPulumiAzureContainerAppEnvironment("env", appGroup)
    .WithPulumiStack(appStack);

// The reference gives the API its role on the storage account. The role assignment is part of the app stack, where
// the identity is, and reads the account from the data stack.
var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithComputeEnvironment(env)
    .WithHttpHealthCheck("/health")
    .WithReference(forecasts)
    .WaitFor(forecasts);

builder.AddDotnetProject("webfrontend", "../Aspire-StarterApplication.1.Web/Aspire-StarterApplication.1.Web.csproj")
    .WithComputeEnvironment(env)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(apiService)
    .WaitFor(apiService);

builder.Build().Run();
