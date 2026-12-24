using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure;
using Sheridan.Aspire.Pulumi.Azure.Base;
using Sheridan.Aspire.Pulumi.Azure.EntraId;

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions the Azure resources and Entra ID app registrations below.
// `aspire publish` generates the Pulumi program; `aspire deploy` runs `pulumi up`.
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

var env = builder.AddPulumiAzureContainerAppEnvironment("env", group);

// Entra ID app registration for the API. It exposes the "access_as_user" delegated scope.
// Pulumi creates the registrations when the stack is deployed. Local runs create nothing: the services use the placeholder
// AzureAd settings in their appsettings.Development.json until you add the IDs to this project's user secrets (see README.md).
var apiEntra = builder.AddPulumiEntraId("apiservice-entra")
    .WithApplicationIdUri()
    .WithScope("access_as_user", "Access the weather API on behalf of the signed-in user");

var apiService = builder.AddDotnetProject("apiservice", "../Aspire-StarterApplication.1.ApiService/Aspire-StarterApplication.1.ApiService.csproj")
    .WithComputeEnvironment(env)
    .WithHttpHealthCheck("/health")
    .WithReference(apiEntra);

// A managed identity for the web frontend alone. The other apps in the environment can't use it.
var webIdentity = builder.AddPulumiAzureUserAssignedIdentity("webfrontend-identity", group)
    .HideInRunMode();

// Entra ID app registration for the web frontend. It signs users in and calls the API on their behalf.
// It also reads the signed-in user's profile photo from Microsoft Graph.
// When deployed it authenticates with the frontend's managed identity.
var webEntra = builder.AddPulumiEntraId("webfrontend-entra")
    .WithApiPermissions(apiEntra, "access_as_user")
    .WithApiPermissions(EntraIdApi.MicrosoftGraph, EntraIdApiPermission.Delegated("User.Read"))
    .PublishWithFederatedManagedIdentityCredential(webIdentity);

var webFrontend = builder.AddDotnetProject("webfrontend", "../Aspire-StarterApplication.1.Web/Aspire-StarterApplication.1.Web.csproj")
    .WithComputeEnvironment(env)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(apiService)
    .WaitFor(apiService)
    .WithReference(webEntra)
    .WithPulumiIdentityCredential(webIdentity);

// Redirect URIs for the web frontend's sign-in: the deployed frontend's address, and the local one.
webEntra
    .WithRedirectUris(webFrontend.GetEndpoint("https"), "/signin-oidc", "/signout-callback-oidc")
    .WithRedirectUris("https://localhost:7000/signin-oidc", "https://localhost:7000/signout-callback-oidc");
#if (LocalhostTld)

// Local runs also serve the frontend at its .dev.localhost address, so sign-in has to work from there too.
webEntra.WithRedirectUris("https://webfrontend-LocalhostTldHostNamePrefix.dev.localhost:7000/signin-oidc", "https://webfrontend-LocalhostTldHostNamePrefix.dev.localhost:7000/signout-callback-oidc");
#endif

if (builder.ExecutionContext.IsRunMode)
{
    // The API's scope contains its client ID, which is only known locally once it is in the user secrets.
    if (builder.Configuration["Entra:apiservice-entra:ClientId"] is { Length: > 0 } apiClientId)
    {
        webFrontend.WithEnvironment("DownstreamApis__apiservice-entra__Scopes__0", $"api://{apiClientId}/access_as_user");
    }

    // There is no managed identity on a development machine, so the frontend needs a client secret to sign users in.
    if (builder.Configuration["Entra:webfrontend-entra:ClientSecret"] is { Length: > 0 } clientSecret)
    {
        webFrontend.WithEnvironment("AzureAd__ClientSecret", clientSecret);
    }
}

builder.Build().Run();
