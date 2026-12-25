using Microsoft.Extensions.Configuration;
using Sheridan.Aspire.Pulumi;
using Sheridan.Aspire.Pulumi.Azure.Base;
#if (AiService == "azure-openai")
using Sheridan.Aspire.Pulumi.Azure.CognitiveServices;
#else
using Sheridan.Aspire.Pulumi.Azure.Foundry;
#endif

var builder = DistributedApplication.CreateBuilder(args);

// The Pulumi stack that provisions everything below. `aspire publish` generates the Pulumi
// program; `aspire deploy` runs `pulumi up`. Requires the Pulumi CLI (`pulumi login`).
builder.AddPulumiStack("PulumiStackName");

// The resource group everything below is created in. Every AddPulumiX for an Azure resource takes it.
var group = builder.AddPulumiAzureResourceGroup("shared");

var env = builder.AddPulumiAzureContainerAppEnvironment("env", group);

var webfrontend = builder.AddDotnetProject("webfrontend", "../Aspire-StarterApplication.1.Web/Aspire-StarterApplication.1.Web.csproj")
    .WithComputeEnvironment(env)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health");

// The model the chat talks to, which the frontend gets as the connection string "chat".
if (builder.ExecutionContext.IsRunMode)
{
    // Local runs provision nothing. Without this connection string, the app starts and its page says how to set it.
    // It can name a Foundry Local service or a model that is already deployed to Azure: see README.md.
    // It is passed on as a variable, not as a resource named "chat": resource names must be unique, and the stack is
    // named after the app, which may well be "chat".
    var connectionString = builder.Configuration.GetConnectionString("chat");
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        webfrontend.WithEnvironment("ConnectionStrings__chat", connectionString);
    }
}
else
{
    // The deployed model. Change it here. Which models and versions a region offers, and how much of each your
    // subscription may use, changes often. A capacity of 10 allows 10,000 tokens a minute.
    const string modelName = "gpt-5.4-mini";
    const string modelVersion = "2026-03-17";
    const int capacity = 10;

#if (AiService == "azure-openai")
    var chat = builder.AddPulumiOpenAI("chat-account", group)
        .AddDeployment("chat-model", modelName, modelVersion)
#else
    var chat = builder.AddPulumiFoundry("chat-account", group)
        .AddDeployment("chat-model", modelName, modelVersion, format: "OpenAI")
#endif
        .WithProperties(deployment =>
        {
            deployment.DeploymentName = "chat";
            deployment.SkuName = "GlobalStandard";
            deployment.SkuCapacity = capacity;
        });

    // Also lets the identity the app runs as call the model: the account has no keys.
    webfrontend.WithReference(chat, connectionName: "chat");
}

builder.Build().Run();
