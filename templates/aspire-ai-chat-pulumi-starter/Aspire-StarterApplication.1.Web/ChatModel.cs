using System.ClientModel.Primitives;
using System.Data.Common;
using Azure.Identity;

namespace Aspire_StarterApplication._1.Web;

public static class ChatModel
{
    /// <summary>
    /// Registers an <see cref="Microsoft.Extensions.AI.IChatClient"/> for the connection string, or nothing when there
    /// is none, or it is malformed or misses a part. The page then says how to set it.
    /// </summary>
    public static void AddChatModel(this IHostApplicationBuilder builder, string connectionName)
    {
        var connectionString = builder.Configuration.GetConnectionString(connectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        // A model in Azure is named by its deployment. A service with the OpenAI API, such as Foundry Local, has a
        // model and a key instead: "Endpoint=...;Key=...;Model=...".
        var connection = new DbConnectionStringBuilder();
        try
        {
            connection.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            return;
        }

        if (!connection.TryGetValue("Deployment", out var deployment))
        {
            if (connection.ContainsKey("Key") && connection.ContainsKey("Model") &&
                (!connection.ContainsKey("Endpoint") || Address(connection, "Endpoint") is not null))
            {
                builder.AddOpenAIClient(connectionName).AddChatClient();
            }

            return;
        }

        // Azure has the OpenAI API under /openai/v1/. Foundry accounts serve it on their second endpoint.
        var endpoint = Address(connection, connection.ContainsKey("EndpointAIInference") ? "EndpointAIInference" : "Endpoint");
        if (endpoint is null)
        {
            return;
        }

        // The app signs in with its own identity: its managed identity in Azure, your Azure CLI sign-in locally.
        var token = new BearerTokenPolicy(new DefaultAzureCredential(), "https://ai.azure.com/.default");

        builder.AddOpenAIClient(
                connectionName,
                settings =>
                {
                    settings.Endpoint = new Uri(endpoint, "/openai/v1/");
                    // The client needs a key to be built. The token below replaces it in every request.
                    settings.Key = "unused";
                },
                options => options.AddPolicy(token, PipelinePosition.BeforeTransport))
            .AddChatClient((string)deployment);
    }

    private static Uri? Address(DbConnectionStringBuilder connection, string key) =>
        connection.TryGetValue(key, out var value) &&
        Uri.TryCreate((string)value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri
            : null;
}
