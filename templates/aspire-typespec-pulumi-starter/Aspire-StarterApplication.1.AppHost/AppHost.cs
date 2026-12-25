using Sheridan.Aspire.Pulumi;
#if UseApiManagement
using Sheridan.Aspire.Pulumi.Azure.ApiManagement;
#endif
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

builder.AddDotnetProject("webfrontend", "../Aspire-StarterApplication.1.Web/Aspire-StarterApplication.1.Web.csproj")
    .WithComputeEnvironment(env)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(apiService)
    .WaitFor(apiService);

#if UseApiManagement
// API Management is only declared when publishing or deploying. Local runs call the API directly.
if (!builder.ExecutionContext.IsRunMode)
{
    // The gateway reaches the API at its public address, so the container app needs external ingress.
    apiService.WithExternalHttpEndpoints();

    // Azure shows the publisher name to users of the API and sends notices about the service to the email address.
    var publisherEmail = builder.Configuration["Parameters:publisherEmail"] is { Length: > 0 } email ? email
        : throw new InvalidOperationException("Parameters:publisherEmail must contain the email address of the API Management publisher.");
    var publisherName = builder.Configuration["Parameters:publisherName"] is { Length: > 0 } name ? name
        : throw new InvalidOperationException("Parameters:publisherName must contain the name of the API Management publisher.");

    // Resource names must differ from the Pulumi stack's, which is the name of the app, so these aren't just "apim" and "todo-api".
    var apim = builder.AddPulumiAzureApiManagement("apim-gateway", group, new AzureApiManagementOptions
    {
        PublisherEmail = publisherEmail,
        PublisherName = publisherName,
        Sku = AzureApiManagementSku.Consumption,
    });

    // The operations come from the OpenAPI document that building the Spec project writes. The AppHost
    // references that project, so the document is up to date when the AppHost runs.
    apim.AddApi("todo-gateway-api", "todo", apiService, displayName: "Todo API", subscriptionRequired: false, apiName: "todo-api")
        .WithOpenApi("../Aspire-StarterApplication.1.Spec/obj/openapi/openapi.json");
}

#endif
builder.Build().Run();
