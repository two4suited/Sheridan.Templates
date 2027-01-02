using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;
using YamlDotNet.RepresentationModel;

namespace Aspire.Templates.Tests;

/// <summary>
/// Creates apps with the options the templates offer, builds them, and checks the Pulumi program that
/// <c>aspire publish</c> writes. Publishing needs no Pulumi CLI, container runtime or Azure account.
/// </summary>
public class TemplatePublishTests(TemplateHive hive)
{
    private const string Azure = "aspire-azure-pulumi-starter";
    private const string Aks = "aspire-aks-pulumi-starter";
    private const string AppService = "aspire-appservice-pulumi-starter";
    private const string Entra = "aspire-entra-pulumi-starter";
    private const string TypeSpec = "aspire-typespec-pulumi-starter";
    private const string TypeSpecEntra = "aspire-typespec-entra-pulumi-starter";
    private const string Empty = "aspire-pulumi-empty";
    private const string Postgres = "aspire-postgres-pulumi-starter";
    private const string ServiceBus = "aspire-servicebus-pulumi-starter";
    private const string Cosmos = "aspire-cosmos-pulumi-starter";
    private const string React = "aspire-react-pulumi-starter";
    private const string AiChat = "aspire-ai-chat-pulumi-starter";
    private const string MultiStack = "aspire-multistack-pulumi-starter";
    private const string PrivateNetwork = "aspire-private-network-pulumi-starter";

    private static readonly TimeSpan s_buildTimeout = TimeSpan.FromMinutes(10);

    private static readonly Dictionary<string, string> s_parameters = new()
    {
        ["Parameters__acme_email"] = "admin@example.com",
        ["Parameters__hostname"] = "app.example.com",
        ["Parameters__publisherEmail"] = "api-owners@example.com",
        ["Parameters__publisherName"] = "Example",
    };

    [Fact]
    public Task Empty_WithDefaults() => BuildAndPublishAsync(Empty, check: app =>
        Assert.Contains(app.Resources, r => Text(r.Value, "type") == "azure-native:app:ManagedEnvironment"));

    [Theory]
    [InlineData("--no-https")]
    [InlineData("--localhost-tld")]
    public Task Empty_WithOption(string option) => BuildAndPublishAsync(Empty, [option]);

    [Fact]
    public Task Postgres_WithDefaults() => BuildAndPublishAsync(Postgres, check: app =>
    {
        foreach (var type in new[] { "Server", "Database", "Administrator" })
        {
            Assert.Contains(app.Resources, r => Text(r.Value, "type") == $"azure-native:dbforpostgresql:{type}");
        }

        // No password: only Entra sign-in, with the environment's identity as the administrator. The connection string
        // names the server, so it is only added while deploying.
        var server = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:dbforpostgresql:Server");
        Assert.Equal("Enabled", Text(server, "properties", "authConfig", "activeDirectoryAuth"));
        Assert.Equal("Disabled", Text(server, "properties", "authConfig", "passwordAuth"));
        var administrator = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:dbforpostgresql:Administrator");
        Assert.Equal("${envIdentity.principalId}", Text(administrator, "properties", "objectId"));
    });

    /// <summary>Also the name of the database's entity.</summary>
    [Fact]
    public Task Postgres_WithEntityName() => BuildAndPublishAsync(Postgres, name: "Forecast");

    [Fact]
    public Task Postgres_WithRedisCache() => BuildAndPublishAsync(Postgres, ["--use-redis-cache"], check: app =>
        Assert.Contains(app.Resources, r => Text(r.Value, "type") == "azure-native:redisenterprise:RedisEnterprise"));

    /// <summary><c>dotnet test</c> in the app checks a round trip through the database, which runs in a container.</summary>
    [Fact]
    public async Task Postgres_GeneratedTestReadsAndWritesTheDatabase()
    {
        Assert.SkipUnless(await Templates.IsDockerAvailableAsync(), "Docker is not running.");
        await DotnetTestWorks(Postgres, "xUnit.net", "v3");
    }

    [Fact]
    public Task ServiceBus_WithDefaults() => BuildAndPublishAsync(ServiceBus, check: app =>
    {
        var namespaceName = Assert.Single(app.Resources, r => Text(r.Value, "type") == "azure-native:servicebus:Namespace").Key;
        Assert.Equal(
            ["orders", "processed-orders"],
            app.Resources.Values.Where(r => Text(r, "type") == "azure-native:servicebus:Queue").Select(r => Text(r, "properties", "queueName")).Order(StringComparer.Ordinal));
        foreach (var resource in new[] { "apiserviceApp", "workerApp", "webfrontendApp" })
        {
            Assert.Equal("azure-native:app:ContainerApp", Text(app.Resources[resource], "type"));
        }

        // The apps sign in with the environment's identity, which owns the namespace's data.
        var role = Assert.Single(app.Resources.Values,
            r => Text(r, "type") == "azure-native:authorization:RoleAssignment" && Text(r, "properties", "scope") == $"${{{namespaceName}.id}}");
        Assert.Equal("${envIdentity.principalId}", Text(role, "properties", "principalId"));
        Assert.EndsWith("/090c5cfd-751d-490a-894a-3ce6f1109419", Text(role, "properties", "roleDefinitionId"), StringComparison.Ordinal);

        // The worker scales on the length of the queue, down to no replicas.
        var scale = app.Resources["workerApp"]["properties"]["template"]["scale"];
        Assert.Equal("0", Text(scale, "minReplicas"));
        var rule = Assert.Single((YamlSequenceNode)scale["rules"])["custom"];
        Assert.Equal("azure-servicebus", Text(rule, "type"));
        Assert.Equal("orders", Text(rule, "metadata", "queueName"));
        Assert.Equal($"${{{namespaceName}.name}}", Text(rule, "metadata", "namespace"));
        Assert.Equal("${envIdentity.id}", Text(rule, "identity"));
    });

    /// <summary><c>dotnet test</c> in the app sends an order through the Service Bus emulator, which runs in containers.</summary>
    [Fact]
    public async Task ServiceBus_GeneratedTestSendsAnOrderThroughTheWorker()
    {
        Assert.SkipUnless(await Templates.IsDockerAvailableAsync(), "Docker is not running.");
        await DotnetTestWorks(ServiceBus, "xUnit.net", "v3");
    }

    /// <summary>The app is named like a queue, so the name of the stack has a suffix.</summary>
    [Fact]
    public Task ServiceBus_WithNameOfAResource() => BuildAndPublishAsync(ServiceBus, name: "Orders", check: app =>
        Assert.Equal("orders-app", Assert.Single(app.Programs.Keys)));

    // The frontend's namespace is then Web.Web, or App is also the name of the root component.
    [Theory]
    [InlineData("Web")]
    [InlineData("App")]
    public Task ServiceBus_WithName(string name) => BuildAndPublishAsync(ServiceBus, name: name);

    [Fact]
    public Task Cosmos_WithDefaults() => BuildAndPublishAsync(Cosmos, check: app =>
    {
        foreach (var type in new[] { "DatabaseAccount", "SqlResourceSqlDatabase", "SqlResourceSqlContainer", "SqlResourceSqlRoleAssignment" })
        {
            Assert.Contains(app.Resources, r => Text(r.Value, "type") == $"azure-native:cosmosdb:{type}");
        }

        // No keys: only Entra sign-in, and the environment's identity reads and writes the data. The connection string
        // names the account, so it is only added while deploying.
        var account = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:cosmosdb:DatabaseAccount");
        Assert.Equal("true", Text(account, "properties", "disableLocalAuth"), ignoreCase: true);
        var role = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:cosmosdb:SqlResourceSqlRoleAssignment");
        Assert.Equal("${envIdentity.principalId}", Text(role, "properties", "principalId"));

        // The names in Cosmos DB, which differ from the names of the resources in the AppHost.
        var database = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:cosmosdb:SqlResourceSqlDatabase");
        Assert.Equal("appdb", Text(database, "properties", "databaseName"));
        var container = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:cosmosdb:SqlResourceSqlContainer");
        Assert.Equal("items", Text(container, "properties", "containerName"));
    });

    [Theory]
    // Names that resources of the AppHost are likely to have: the stack is named after the app.
    [InlineData("Cosmos")]
    // Also the name of the frontend's root component.
    [InlineData("App")]
    // The frontend's namespace is then Web.Web.
    [InlineData("Web")]
    // Also the name of the frontend's client of the API.
    [InlineData("TodoApiClient")]
    [InlineData("Contoso.Microsoft.System")]
    public Task Cosmos_WithName(string name) => BuildAndPublishAsync(Cosmos, name: name);

    /// <summary><c>dotnet test</c> in the app checks a round trip through the database, which is the emulator in a container.</summary>
    [Fact]
    public async Task Cosmos_GeneratedTestReadsAndWritesTheDatabase()
    {
        Assert.SkipUnless(await Templates.IsDockerAvailableAsync(), "Docker is not running.");
        await DotnetTestWorks(Cosmos, "xUnit.net", "v3");
    }

    [Fact]
    public Task React_WithDefaults() => BuildAndPublishAsync(React, check: app =>
    {
        foreach (var (name, external) in new[] { ("apiservice", "false"), ("webfrontend", "true") })
        {
            var resource = app.Resources[$"{name}App"];
            Assert.Equal("azure-native:app:ContainerApp", Text(resource, "type"));
            Assert.Equal(external, Text(resource, "properties", "configuration", "ingress", "external"));
            // Built and pushed to the environment's registry.
            var image = Text(resource["properties"]["template"]["containers"][0], "image");
            Assert.StartsWith($"${{envRegistry.loginServer}}/{name}:", image, StringComparison.Ordinal);
        }

        // The deployed frontend forwards /api to the API, as the Vite dev server does in local runs.
        var settings = ((YamlSequenceNode)app.Resources["webfrontendApp"]["properties"]["template"]["containers"][0]["env"])
            .ToDictionary(e => Text(e, "name")!, e => Text(e, "value"));
        Assert.Equal("/api/{**catch-all}", settings["REVERSEPROXY__ROUTES__api__MATCH__PATH"]);
        Assert.Equal("https+http://apiservice", settings["REVERSEPROXY__CLUSTERS__api__DESTINATIONS__destination1__ADDRESS"]);
        Assert.Equal("https://apiservice.internal.${env.defaultDomain}", settings["services__apiservice__https__0"]);
    });

    /// <summary>The name of the frontend's folder, which its resource must not have.</summary>
    [Fact]
    public Task React_WithName() => BuildAndPublishAsync(React, name: "Frontend");

    [Theory]
    [InlineData("--no-https")]
    [InlineData("--localhost-tld")]
    public Task React_WithOption(string option) => BuildAndPublishAsync(React, [option]);

    [Fact]
    public Task AiChat_WithDefaults() => BuildAndPublishAsync(AiChat, check: app => AssertModel(app, "AIServices"));

    [Fact]
    public Task AiChat_WithAzureOpenAI() => BuildAndPublishAsync(AiChat, ["--ai-service", "azure-openai"], check: app => AssertModel(app, "OpenAI"));

    /// <summary>The stack is named after the app, so no resource of the AppHost may have a name an app is likely to have.</summary>
    [Theory]
    [InlineData("Chat", "foundry", "AIServices")]
    [InlineData("Foundry", "foundry", "AIServices")]
    [InlineData("openai", "azure-openai", "OpenAI")]
    [InlineData("Web", "foundry", "AIServices")]
    [InlineData("Client", "foundry", "AIServices")]
    [InlineData("App", "foundry", "AIServices")]
    [InlineData("Contoso.Microsoft.System", "foundry", "AIServices")]
    public Task AiChat_WithName(string name, string service, string kind) =>
        BuildAndPublishAsync(AiChat, ["--ai-service", service], name, app => AssertModel(app, kind));

    /// <summary>The page shows how to set the model, unless the connection string has all its parts.</summary>
    [Fact]
    public Task AiChat_PageFollowsTheConnectionString() => WithAppAsync(AiChat, "TestApp", [], async (directory, cancellationToken) =>
    {
        await BuildAsync(directory, Path.Combine("TestApp.Web", "TestApp.Web.csproj"), cancellationToken);

        (string ConnectionString, bool HasModel)[] cases =
        [
            ("", false),
            ("not a connection string", false),
            ("Endpoint=https://example.openai.azure.com/", false),
            ("Deployment=chat", false),
            ("Endpoint=example;Deployment=chat", false),
            ("Endpoint=http://localhost:1/v1/;Key=unused", false),
            ("Endpoint=https://example.openai.azure.com/;Deployment=chat", true),
            ("Endpoint=https://example.cognitiveservices.azure.com/;EndpointAIInference=https://example.services.ai.azure.com/models;Deployment=chat", true),
            ("Endpoint=http://localhost:1/v1/;Key=unused;Model=some-model", true),
        ];
        foreach (var (connectionString, hasModel) in cases)
        {
            var page = await GetHomePageAsync(Path.Combine(directory, "TestApp.Web"), connectionString, cancellationToken);
            Assert.True(hasModel == page.Contains("aria-label=\"Message\"", StringComparison.Ordinal), $"Connection string '{connectionString}':{Environment.NewLine}{page}");
            Assert.True(hasModel != page.Contains("No model is configured", StringComparison.Ordinal), $"Connection string '{connectionString}':{Environment.NewLine}{page}");
        }
    });

    private static async Task<string> GetHomePageAsync(string web, string connectionString, CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        using var process = new AspireCli.CliProcess("dotnet", web, ["run", "--no-build", "--no-launch-profile"], new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["HTTP_PORTS"] = port.ToString(CultureInfo.InvariantCulture),
            ["ConnectionStrings__chat"] = connectionString,
        });
        using var http = new HttpClient();

        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (true)
        {
            try
            {
                return await http.GetStringAsync($"http://127.0.0.1:{port}/", cancellationToken);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null && !process.HasExited && DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }
        }
    }

    /// <summary>The account without keys, the model on it, the frontend's connection to it, and the role that lets the app's identity call it.</summary>
    private static void AssertModel(PublishedApp app, string kind)
    {
        var (accountId, account) = Assert.Single(app.Resources, r => Text(r.Value, "type") == "azure-native:cognitiveservices:Account");
        Assert.Equal(kind, Text(account, "properties", "kind"));
        Assert.Equal("true", Text(account, "properties", "properties", "disableLocalAuth"), ignoreCase: true);

        var deployment = Assert.Single(app.Resources.Values, r => Text(r, "type") == "azure-native:cognitiveservices:Deployment");
        Assert.Equal("chat", Text(deployment, "properties", "deploymentName"));
        Assert.Equal("gpt-5.4-mini", Text(deployment, "properties", "properties", "model", "name"));
        Assert.Equal("2026-03-17", Text(deployment, "properties", "properties", "model", "version"));
        Assert.Equal("OpenAI", Text(deployment, "properties", "properties", "model", "format"));
        Assert.Equal("GlobalStandard", Text(deployment, "properties", "sku", "name"));
        Assert.Equal("10", Text(deployment, "properties", "sku", "capacity"));

        // The frontend refers to the deployment as "chat". The connection string itself contains the account's endpoint,
        // so it is only added while deploying.
        var environment = (YamlSequenceNode)app.Resources["webfrontendApp"]["properties"]["template"]["containers"][0]["env"];
        var model = Assert.Single(environment, e => Text(e, "name") == "CHAT_MODELNAME");
        Assert.Equal("chat", Text(model, "value"));

        // Cognitive Services OpenAI User.
        Assert.Contains(app.Resources.Values, r =>
            Text(r, "type") == "azure-native:authorization:RoleAssignment" &&
            Text(r, "properties", "principalId") == "${envIdentity.principalId}" &&
            Text(r, "properties", "scope") == $"${{{accountId}.id}}" &&
            Text(r, "properties", "roleDefinitionId")!.EndsWith("/5e0bd9bd-7b93-4f28-af87-19fc36ad61bd", StringComparison.Ordinal));
    }

    [Fact]
    public Task AppService_WithDefaults() => BuildAndPublishAsync(AppService, check: app =>
    {
        foreach (var type in new[] { "web:AppServicePlan", "containerregistry:Registry" })
        {
            Assert.Single(app.Resources, r => Text(r.Value, "type") == $"azure-native:{type}");
        }

        var plan = app.Resources.Values.Single(r => Text(r, "type") == "azure-native:web:AppServicePlan");
        Assert.Equal("P0V3", Text(plan, "properties", "sku", "name"));

        // No dashboard: the two sites of the app are the only ones.
        Assert.Equal(2, app.Resources.Count(r => Text(r.Value, "type") == "azure-native:web:WebApp"));

        foreach (var site in new[] { "apiserviceSite", "webfrontendSite" })
        {
            Assert.Equal("azure-native:web:WebApp", Text(app.Resources[site], "type"));
        }

        AssertAppServiceReference(app);
    });

    /// <summary>The cache is Azure Managed Redis, not a container, which App Service could not start as the AppHost declares it.</summary>
    [Fact]
    public Task AppService_WithRedisCache() => BuildAndPublishAsync(AppService, ["--use-redis-cache"], check: app =>
    {
        Assert.Contains(app.Resources, r => Text(r.Value, "type") == "azure-native:redisenterprise:RedisEnterprise");
        Assert.Contains(app.Resources, r => Text(r.Value, "type") == "azure-native:redisenterprise:AccessPolicyAssignment");
        Assert.Equal(2, app.Resources.Count(r => Text(r.Value, "type") == "azure-native:web:WebApp"));
    });

    /// <summary>The API's address is an https one even without HTTPS locally, so the frontend has to accept that scheme.</summary>
    [Fact]
    public Task AppService_WithoutHttps() => WithAppAsync(AppService, "TestApp", ["--no-https"], async (directory, cancellationToken) =>
    {
        await BuildAsync(directory, "TestApp.slnx", cancellationToken);
        AssertAppServiceReference(await PublishAsync(directory, cancellationToken));
        Assert.Contains("\"https+http://apiservice\"", await File.ReadAllTextAsync(Path.Combine(directory, "TestApp.Web", "Program.cs"), cancellationToken), StringComparison.Ordinal);
    });

    // The template has its own Web/Program.cs. The frontend's namespace is then Web.Web, or the app is named like the root component.
    [Theory]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("App")]
    public Task AppService_WithName(string name) => BuildAndPublishAsync(AppService, name: name);

    [Fact]
    public Task PrivateNetwork_WithDefaults() => BuildAndPublishAsync(PrivateNetwork, check: app =>
    {
        app.Single("azure-native:network:VirtualNetwork");
        var subnets = app.OfType("azure-native:network:Subnet").ToArray();
        Assert.Equal(2, subnets.Length);
        var appsSubnet = Assert.Single(subnets, s => Text(s, "properties", "addressPrefix") == "10.0.0.0/23");
        Assert.Contains("Microsoft.App/environments", appsSubnet.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            "${appNetworkappsSubnet.id}",
            Text(app.Single("azure-native:app:ManagedEnvironment"), "properties", "vnetConfiguration", "infrastructureSubnetId"));

        AssertPrivateEndpoints(app, "postgresqlServer", "vault");

        // Neither data store is reachable from the internet, and no firewall rule lets Azure services in.
        Assert.Equal("Disabled", Text(app.Single("azure-native:dbforpostgresql:Server"), "properties", "network", "publicNetworkAccess"));
        Assert.Empty(app.OfType("azure-native:dbforpostgresql:FirewallRule"));
        Assert.Equal("Disabled", Text(app.Single("azure-native:keyvault:Vault"), "properties", "properties", "publicNetworkAccess"));

        AssertDnsZones(app, "privatelink.postgres.database.azure.com", "privatelink.vaultcore.azure.net");
        // The environment's identity, which all its apps share, may read the vault's secrets (Key Vault Secrets User).
        var grant = Assert.Single(app.OfType("azure-native:authorization:RoleAssignment"), r => Text(r, "properties", "scope") == "${appSecrets.id}");
        Assert.Contains("4633458b-17de-408a-b874-0445c86b69e6", Text(grant, "properties", "roleDefinitionId"), StringComparison.Ordinal);
    });

    [Theory]
    // Not the name of a resource, which would clash with the Pulumi stack's.
    [InlineData("Vault")]
    // The name of the API's entity.
    [InlineData("Forecast")]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("App")]
    public Task PrivateNetwork_WithName(string name) => BuildAndPublishAsync(PrivateNetwork, name: name);

    [Fact]
    public Task PrivateNetwork_WithRedisCache() => BuildAndPublishAsync(PrivateNetwork, ["--use-redis-cache"], check: app =>
    {
        AssertPrivateEndpoints(app, "postgresqlServer", "vault", "redisEnterprise");
        AssertDnsZones(app, "privatelink.postgres.database.azure.com", "privatelink.vaultcore.azure.net", "privatelink.redis.azure.net");
        Assert.Equal("Disabled", Text(app.Single("azure-native:redisenterprise:RedisEnterprise"), "properties", "publicNetworkAccess"));
    });

    [Fact]
    public Task Azure_WithDefaults() => BuildAndPublishAsync(Azure);

    [Fact]
    public Task Azure_WithRedisCache() => BuildAndPublishAsync(Azure, ["--use-redis-cache"], check: app =>
        Assert.Contains(app.Resources, r => Text(r.Value, "type") == "azure-native:redisenterprise:RedisEnterprise"));

    [Fact]
    public Task Azure_WithoutHttps() => BuildAndPublishAsync(Azure, ["--no-https"]);

    [Fact]
    public Task Azure_WithLocalhostTld() => BuildAndPublishAsync(Azure, ["--localhost-tld"]);

    [Theory]
    [InlineData("My.App")]
    [InlineData("my-app")]
    [InlineData("1App")]
    [InlineData("my-app_x&y")]
    // The frontend's namespace is then Web.Web.
    [InlineData("Web")]
    // Also the name of the root component.
    [InlineData("App")]
    // The imports of the frontend must not take System or Microsoft for part of the app's name.
    [InlineData("Contoso.Microsoft.System")]
    public Task Azure_WithName(string name) => BuildAndPublishAsync(Azure, name: name);

    [Fact]
    public Task Aks_WithDefaults() => BuildAndPublishAsync(Aks, check: AssertAksSettings);

    [Fact]
    public Task Aks_WithRedisCache() => BuildAndPublishAsync(Aks, ["--use-redis-cache"], check: AssertAksSettings);

    [Theory]
    [InlineData("--no-https", false)]
    [InlineData("--localhost-tld", true)]
    public Task Aks_WithOption(string option, bool redirect) => BuildAndPublishAsync(Aks, [option], check: app => AssertAksSettings(app, redirect));

    /// <summary>
    /// The deployed frontend redirects visitors from plain HTTP to HTTPS, but not the gateway's health probe, which asks
    /// the host <c>localhost</c> and would take the app out of service on a redirect.
    /// </summary>
    [Fact]
    public Task Aks_FrontendRedirectsVisitorsButNotTheHealthProbe() => WithAppAsync(Aks, "TestApp", [], async (directory, cancellationToken) =>
    {
        var web = Path.Combine(directory, "TestApp.Web");
        await BuildAsync(directory, Path.Combine("TestApp.Web", "TestApp.Web.csproj"), cancellationToken);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        // As on the cluster, where the published ConfigMap sets these.
        using var process = new AspireCli.CliProcess("dotnet", web, ["run", "--no-build", "--no-launch-profile"], new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
            ["HTTP_PORTS"] = port.ToString(CultureInfo.InvariantCulture),
            ["HTTPS_PORT"] = "443",
            ["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "true",
        });
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

        async Task<HttpStatusCode> GetAsync(string host, string? forwardedProto)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/");
            request.Headers.Host = host;
            if (forwardedProto is not null)
            {
                request.Headers.Add("X-Forwarded-Proto", forwardedProto);
            }

            using var response = await http.SendAsync(request, cancellationToken);
            return response.StatusCode;
        }

        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (true)
        {
            try
            {
                Assert.Equal(HttpStatusCode.OK, await GetAsync("localhost", forwardedProto: null));
                break;
            }
            catch (HttpRequestException) when (!process.HasExited && DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }
        }

        Assert.Equal(HttpStatusCode.TemporaryRedirect, await GetAsync("app.example.com", "http"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync("app.example.com", "https"));
    });

    [Fact]
    public Task MultiStack_WithDefaults() => BuildAndPublishAsync(MultiStack, stacks: 2, check: app =>
    {
        var data = app.Programs["testapp-data"];
        var apps = app.Programs["testapp"];

        // The data stack has the storage account and its container, and nothing of the app.
        Assert.Contains(data, r => Text(r.Value, "type") == "azure-native:storage:StorageAccount");
        Assert.Equal("forecasts", Text(data["forecaststoreforecastcontainer"], "properties", "containerName"));
        Assert.DoesNotContain(data, r => Text(r.Value, "type") is "azure-native:app:ContainerApp" or "azure-native:authorization:RoleAssignment");

        Assert.Contains(apps, r => Text(r.Value, "type") == "azure-native:app:ManagedEnvironment");
        Assert.Contains("apiserviceApp", apps.Keys);
        Assert.Contains("webfrontendApp", apps.Keys);
        Assert.DoesNotContain(apps, r => Text(r.Value, "type") == "azure-native:storage:StorageAccount");

        // The app stack reads the data stack: the API's identity gets its role on the storage account from there.
        var (reference, stack) = Assert.Single(apps, r => Text(r.Value, "type") == "pulumi:pulumi:StackReference");
        Assert.EndsWith("/testapp-data/production", Text(stack, "properties", "name"), StringComparison.Ordinal);
        // The role is Storage Blob Data Contributor, on the account whose ID the data stack gives out.
        Assert.True(((YamlMappingNode)app.Documents["testapp-data"]["outputs"]).Children.ContainsKey("xs_forecaststore_id"));
        var role = Assert.Single(apps.Values, r => Text(r, "type") == "azure-native:authorization:RoleAssignment"
            && Text(r, "properties", "scope") == $"${{{reference}.outputs[\"xs_forecaststore_id\"]}}");
        Assert.Contains("ba92f5b4-2d11-453d-a403-e96b0029c9fe", role.ToString(), StringComparison.Ordinal);
    });

    /// <summary>
    /// The app stack is named after the app, so an app named like a resource would clash with it. The last names are
    /// those of parts of the app.
    /// </summary>
    [Theory]
    [InlineData("Storage")]
    [InlineData("Data")]
    [InlineData("Blobs")]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("App")]
    public Task MultiStack_WithName(string name) => BuildAndPublishAsync(MultiStack, name: name, stacks: 2);

    /// <summary>Both stacks get the suffix of an app that is named like a resource.</summary>
    [Fact]
    public Task MultiStack_WithNameOfAResource() => BuildAndPublishAsync(MultiStack, name: "Env", stacks: 2, check: app =>
        Assert.Equal(["env-app", "env-app-data"], app.Programs.Keys.Order(StringComparer.Ordinal)));

    /// <summary><c>dotnet test</c> in the app checks a round trip through Blob Storage, whose emulator is a container.</summary>
    [Fact]
    public async Task MultiStack_GeneratedTestReadsAndWritesBlobStorage()
    {
        Assert.SkipUnless(await Templates.IsDockerAvailableAsync(), "Docker is not running.");
        await DotnetTestWorks(MultiStack, "xUnit.net", "v3");
    }

    [Fact]
    public Task Entra_WithDefaults() => BuildAndPublishAsync(Entra, check: AssertEntraSettings);

    [Theory]
    [InlineData("My.App")]
    [InlineData("1App")]
    // The template has its own _Imports.razor.
    [InlineData("Web")]
    public Task Entra_WithName(string name) => BuildAndPublishAsync(Entra, name: name, check: AssertEntraSettings);

    [Fact]
    public Task Entra_WithLocalhostTld() => BuildAndPublishAsync(Entra, ["--localhost-tld"], check: app =>
    {
        AssertEntraSettings(app);

        // Local runs also serve the frontend at its .dev.localhost address, on the same port, so sign-in works from it too.
        var redirectUris = ((YamlSequenceNode)app.Resources["webfrontendEntraApp"]["properties"]["web"]["redirectUris"]).Select(u => u.ToString()).ToArray();
        var local = redirectUris.Single(u => Regex.IsMatch(u, "^https://localhost:[0-9]+/signin-oidc$"));
        var port = new Uri(local).Port;
        foreach (var path in new[] { "signin-oidc", "signout-callback-oidc" })
        {
            Assert.Contains($"https://webfrontend-testapp.dev.localhost:{port}/{path}", redirectUris);
        }
    });

    [Fact]
    public Task TypeSpecEntra_WithDefaults() => BuildAndPublishAsync(TypeSpecEntra, check: AssertTypeSpecEntraSettings);

    [Fact]
    public Task TypeSpecEntra_WithLocalhostTld() => BuildAndPublishAsync(TypeSpecEntra, ["--localhost-tld"], check: app =>
    {
        AssertTypeSpecEntraSettings(app);

        // Local runs also serve the frontend at its .dev.localhost address, on the same port, so sign-in works from it too.
        var redirectUris = ((YamlSequenceNode)app.Resources["webfrontendEntraApp"]["properties"]["web"]["redirectUris"]).Select(u => u.ToString()).ToArray();
        var local = redirectUris.Single(u => Regex.IsMatch(u, "^https://localhost:[0-9]+/signin-oidc$"));
        var port = new Uri(local).Port;
        foreach (var path in new[] { "signin-oidc", "signout-callback-oidc" })
        {
            Assert.Contains($"https://webfrontend-testapp.dev.localhost:{port}/{path}", redirectUris);
        }
    });

    // The template has its own _Imports.razor and Web/Program.cs.
    [Theory]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("App")]
    [InlineData("Contoso.Microsoft.System")]
    public Task TypeSpecEntra_WithName(string name) => BuildAndPublishAsync(TypeSpecEntra, name: name, check: AssertTypeSpecEntraSettings);

    [Theory]
    [InlineData("--no-https")]
    [InlineData("--localhost-tld")]
    public Task TypeSpec_WithOption(string option) => BuildAndPublishAsync(TypeSpec, [option]);

    // The Pulumi stack is named after the app, which must not clash with the names of the API Management resources.
    [Theory]
    [InlineData("Apim")]
    [InlineData("Todo-Api")]
    public Task TypeSpec_WithApiManagement(string name) => BuildAndPublishAsync(TypeSpec, ["--use-api-management"], name: name, check: app =>
    {
        YamlNode Single(string type) => Assert.Single(app.Resources.Values, r => Text(r, "type") == $"azure-native:apimanagement:{type}");

        var service = Single("ApiManagementService");
        Assert.Equal("Consumption", Text(service, "properties", "sku", "name"));
        Assert.Equal("api-owners@example.com", Text(service, "properties", "publisherEmail"));
        Assert.Contains("${apiserviceApp.configuration.ingress.fqdn}", Text(Single("Backend"), "properties", "url"));

        // The gateway calls the container app at its public address.
        Assert.Equal("True", Text(app.Resources["apiserviceApp"], "properties", "configuration", "ingress", "external"), ignoreCase: true);
        Assert.Contains("set-backend-service", Text(Single("ApiPolicy"), "properties", "value"), StringComparison.Ordinal);

        // The API's operations come from the document built from the spec.
        var api = Single("Api");
        Assert.Equal("todo-api", Text(api, "properties", "apiId"));
        Assert.Equal("False", Text(api, "properties", "subscriptionRequired"), ignoreCase: true);
        Assert.Equal("openapi+json", Text(api, "properties", "format"));
        var operations = JsonNode.Parse(Text(api, "properties", "value")!)!["paths"]!.AsObject()
            .SelectMany(path => path.Value!.AsObject().Where(o => o.Value is JsonObject).Select(o => $"{o.Key} {path.Key}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(["delete /todos/{id}", "get /todos", "get /todos/{id}", "post /todos", "put /todos/{id}"], operations);
    });

    // The frontend's namespaces are then Web.Web, or Client.Web beside the client in Client.Client.
    [Theory]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("App")]
    public Task TypeSpec_WithName(string name) => BuildAndPublishAsync(TypeSpec, name: name);

    // minimal is the default, so this also checks an app without API Management.
    [Theory]
    [InlineData("minimal")]
    [InlineData("controllers")]
    public Task TypeSpec_WithApiStyle(string style) => BuildAndPublishAsync(TypeSpec, ["--api-style", style], check: app =>
    {
        Assert.DoesNotContain(app.Resources.Values, r => Text(r, "type")!.StartsWith("azure-native:apimanagement:", StringComparison.Ordinal));
        Assert.Equal("False", Text(app.Resources["apiserviceApp"], "properties", "configuration", "ingress", "external"), ignoreCase: true);
    });

    [Theory]
    [InlineData("minimal")]
    [InlineData("controllers")]
    public Task TypeSpec_ApiBuildsWithBearerAuthentication(string style) => WithAppAsync(TypeSpec, "TestApp", ["--api-style", style], async (directory, cancellationToken) =>
    {
        var spec = Path.Combine(directory, "TestApp.Spec", "main.tsp");
        var text = await File.ReadAllTextAsync(spec, cancellationToken);
        Assert.Contains("@useAuth(NoAuth)", text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(spec, text.Replace("@useAuth(NoAuth)", "@useAuth(BearerAuth)", StringComparison.Ordinal), cancellationToken);

        // The frontend needs a change of its own, which the template's README describes.
        await BuildAsync(directory, Path.Combine("TestApp.ApiService", "TestApp.ApiService.csproj"), cancellationToken);
    });

    /// <summary>Both builds generate code from the spec into the same folders, so one has to wait for the other.</summary>
    [Fact]
    public Task TypeSpec_BuildsAtTheSameTimeAfterSpecChange() => WithAppAsync(TypeSpec, "TestApp", [], async (directory, cancellationToken) =>
    {
        await BuildAsync(directory, "TestApp.slnx", cancellationToken);
        await File.AppendAllTextAsync(Path.Combine(directory, "TestApp.Spec", "main.tsp"), "// Changed\n", cancellationToken);

        await Task.WhenAll(
            BuildAsync(directory, Path.Combine("TestApp.ApiService", "TestApp.ApiService.csproj"), cancellationToken),
            BuildAsync(directory, Path.Combine("TestApp.Web", "TestApp.Web.csproj"), cancellationToken));
    });

    /// <summary>
    /// <c>dotnet test</c> uses VSTest or Microsoft.Testing.Platform, depending on the test framework. The test itself starts
    /// the whole app.
    /// </summary>
    [Theory]
    [InlineData(Azure, "MSTest", null)]
    [InlineData(Azure, "NUnit", null)]
    [InlineData(Azure, "xUnit.net", "v2")]
    [InlineData(Azure, "xUnit.net", "v3")]
    [InlineData(Azure, "xUnit.net", "v3mtp")]
    [InlineData(Aks, "MSTest", null)]
    [InlineData(TypeSpec, "xUnit.net", "v3mtp")]
    [InlineData(TypeSpecEntra, "xUnit.net", "v3mtp")]
    [InlineData(React, "xUnit.net", "v3")]
    public Task DotnetTestWorks(string template, string framework, string? xunitVersion) =>
        WithAppAsync(template, "TestApp", ["--test-framework", framework, .. xunitVersion is null ? Array.Empty<string>() : ["--xunit-version", xunitVersion]], async (directory, cancellationToken) =>
        {
            await BuildAsync(directory, "TestApp.slnx", cancellationToken);
            var result = await AspireCli.RunDotnetAsync(directory, ["test", "--no-build"], s_buildTimeout, cancellationToken);
            Assert.True(result.ExitCode == 0, $"'dotnet test' failed with exit code {result.ExitCode}.{Environment.NewLine}{result.Output}");
        });

    [Fact]
    public void Templates_ReferenceReleasedAspNetCorePackages()
    {
        var references = Directory.EnumerateFiles(Templates.Directory, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(File.ReadLines)
            .Where(line => line.Contains("Include=\"Microsoft.AspNetCore.", StringComparison.Ordinal) && line.Contains("Version=", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(references);
        Assert.All(references, line => Assert.Matches("Version=\"[0-9.]+\"", line));
    }

    /// <summary>
    /// <c>aspire new</c> replaces this version by the latest one, which only works while the projects contain the same text.
    /// Dependabot updates the projects only, so change <c>template.json</c> by hand in its pull request.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void Template_ReplacesTheAspireVersionInItsProjects(string template)
    {
        var directory = Path.Combine(Templates.Directory, template);
        var symbol = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, ".template.config", "template.json")))!["symbols"]!["AspirePackagesVersion"]!;
        var version = (string)symbol["replaces"]!;
        Assert.Equal(version, (string?)symbol["defaultValue"]);

        var references = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(File.ReadLines)
            .Where(line => line.Contains("Include=\"Aspire.", StringComparison.Ordinal) && line.Contains("Version=", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(references);
        // Some integrations, such as those for AI, are only released as previews of a version.
        Assert.All(references, line => Assert.Matches($" Version=\"{Regex.Escape(version)}(-preview[.0-9]+)?\"", line));
    }

    public static TheoryData<string> AllTemplates() => new(Templates.Names);

    /// <summary>Without an upper limit, <c>aspire new</c> would pick a major version that the Sheridan packages aren't built for.</summary>
    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void Template_StaysOnOneAspireMajorVersion(string template)
    {
        var file = Path.Combine(Templates.Directory, template, ".template.config", "aspirecli.host.json");
        var range = (string)JsonNode.Parse(File.ReadAllText(file))!["symbolInfo"]!["AspirePackagesVersion"]!["valueSource"]!["versionRange"]!;
        var match = Regex.Match(range, @"^\[([0-9]+)\.0\.0,([0-9]+)\.0\.0\)$");
        Assert.True(match.Success, $"Unexpected version range '{range}'.");
        Assert.Equal(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + 1, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>The name needs XML encoding, so creating the app also checks that its solution file can be read.</summary>
    [Theory]
    [MemberData(nameof(AllTemplates))]
    public Task Template_CreatesReadmeGitIgnoreAndWorkflow(string template) => WithAppAsync(template, "my-app_x&y", [], (directory, _) =>
    {
        Assert.True(File.Exists(Path.Combine(directory, "README.md")), "The app has no README.md.");
        Assert.True(File.Exists(Path.Combine(directory, ".gitignore")), "The app has no .gitignore.");
        Assert.True(File.Exists(Path.Combine(directory, ".github", "workflows", "deploy.yml")), "The app has no deploy workflow.");
        // The template engine must leave the workflow as it is: it is the same for every app.
        Assert.Equal(
            File.ReadAllText(Path.Combine(Templates.Directory, template, ".github", "workflows", "deploy.yml")),
            File.ReadAllText(Path.Combine(directory, ".github", "workflows", "deploy.yml")));
        return Task.CompletedTask;
    });

    /// <summary>Visual Studio starts the output that this index names, which has to be the AppHost.</summary>
    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void Template_StartsTheAppHostInVisualStudio(string template)
    {
        var file = Path.Combine(Templates.Directory, template, ".template.config", "template.json");
        var json = JsonNode.Parse(File.ReadAllText(file))!;
        var action = json["postActions"]!.AsArray().Single(a => (string?)a!["id"] == "set-startup-project")!;
        var index = int.Parse((string)action["args"]!["projects"]!, CultureInfo.InvariantCulture);
        Assert.EndsWith(".AppHost.csproj", (string)json["primaryOutputs"]![index]!["path"]!, StringComparison.Ordinal);
    }

    private static void AssertAksSettings(PublishedApp app) => AssertAksSettings(app, expectRedirect: true);

    private static void AssertAksSettings(PublishedApp app, bool expectRedirect)
    {
        var settings = app.Resources
            .Where(r => Text(r.Value, "type") == "kubernetes:core/v1:ConfigMap")
            .Select(r => r.Value["properties"])
            .Single(p => Text(p, "metadata", "name") == "webfrontend-config");
        Assert.Equal("http://apiservice-service:8080", Text(settings, "data", "services__apiservice__http__0"));

        // The frontend redirects plain HTTP to HTTPS, unless the app was created without it.
        Assert.Equal(expectRedirect ? "443" : null, Text(settings, "data", "HTTPS_PORT"));

        // cert-manager only requests a certificate for a listener with a hostname.
        var gateway = app.Resources
            .Where(r => Text(r.Value, "type") == "kubernetes:yaml/v2:ConfigGroup")
            .SelectMany(r => (YamlSequenceNode)r.Value["properties"]["objs"])
            .Single(o => Text(o, "kind") == "Gateway");
        var https = ((YamlSequenceNode)gateway["spec"]["listeners"]).Single(l => Text(l, "protocol") == "HTTPS");
        Assert.Equal("app.example.com", Text(https, "hostname"));
    }

    private static void AssertPrivateEndpoints(PublishedApp app, params string[] groups)
    {
        var endpoints = app.OfType("azure-native:network:PrivateEndpoint")
            .Select(e => e["properties"]["privateLinkServiceConnections"][0]["groupIds"][0].ToString())
            .Order(StringComparer.Ordinal);
        Assert.Equal(groups.Order(StringComparer.Ordinal), endpoints);
        Assert.All(app.OfType("azure-native:network:PrivateEndpoint"), e =>
            Assert.Equal("${appNetworkendpointsSubnet.id}", Text(e, "properties", "subnet", "id")));
        Assert.Equal(groups.Length, app.OfType("azure-native:network:PrivateDnsZoneGroup").Count());
    }

    /// <summary>One private DNS zone for each name, linked to the network and used by one endpoint.</summary>
    private static void AssertDnsZones(PublishedApp app, params string[] zones)
    {
        var declared = app.OfType("azure-native:privatedns:PrivateZone").Select(z => Text(z, "properties", "privateZoneName")!);
        Assert.Equal(zones.Order(StringComparer.Ordinal), declared.Order(StringComparer.Ordinal));
        Assert.Equal(zones.Length, app.OfType("azure-native:privatedns:VirtualNetworkLink").Count());

        var used = app.OfType("azure-native:network:PrivateDnsZoneGroup")
            .Select(g => g["properties"]["privateDnsZoneConfigs"][0]["privateDnsZoneId"].ToString());
        Assert.Equal(zones.Length, used.Distinct().Count());
    }

    /// <summary>
    /// The spec asks for the scope that the AppHost declares on the API's registration, and names the scheme that the
    /// API configures.
    /// </summary>
    private static void AssertTypeSpecEntraSettings(PublishedApp app) => AssertEntraSettings(app, scope =>
    {
        var spec = File.ReadAllText(Path.Combine(app.Directory, $"{app.Name}.Spec", "main.tsp"));
        var scheme = Regex.Match(spec, $"@useAuth\\((\\w+)<\\[\"{Regex.Escape(scope)}\"\\]>\\)");
        Assert.True(scheme.Success, "The spec does not ask for the scope.");
        var api = File.ReadAllText(Path.Combine(app.Directory, $"{app.Name}.ApiService", "Program.cs"));
        Assert.Contains($"Configure<JwtBearerOptions>(\"{scheme.Groups[1].Value}\"", api, StringComparison.Ordinal);
    });

    private static void AssertEntraSettings(PublishedApp app) => AssertEntraSettings(app, scope =>
        Assert.Contains($".RequireScope(\"{scope}\")", File.ReadAllText(Path.Combine(app.Directory, $"{app.Name}.ApiService", "Program.cs")), StringComparison.Ordinal));

    private static void AssertEntraSettings(PublishedApp app, Action<string> assertApiRequiresScope)
    {
        var environment = ((YamlSequenceNode)app.Resources["webfrontendApp"]["properties"]["template"]["containers"][0]["env"])
            .Select(e => Text(e, "name")!)
            .ToArray();

        // Values that contain an output of the registration, such as DownstreamApis__<name>__Scopes__0, are only added while
        // deploying. The entry for app-only tokens has a fixed value and the same name with a suffix.
        var appOnly = new Regex("^DownstreamApis__(.+)AppOnly__RequestAppToken$");
        var api = appOnly.Match(Assert.Single(environment, appOnly.IsMatch)).Groups[1].Value;
        var webDirectory = Path.Combine(app.Directory, $"{app.Name}.Web");
        Assert.Contains($"GetSection(\"DownstreamApis:{api}\")", File.ReadAllText(Path.Combine(webDirectory, "Program.cs")), StringComparison.Ordinal);
        Assert.Contains($"\"{api}\": {{", File.ReadAllText(Path.Combine(webDirectory, "appsettings.Development.json")), StringComparison.Ordinal);

        // The frontend signs in to Entra ID with a managed identity of its own, which the API doesn't have.
        var settings = ((YamlSequenceNode)app.Resources["webfrontendApp"]["properties"]["template"]["containers"][0]["env"])
            .ToDictionary(e => Text(e, "name")!, e => Text(e, "value"));
        Assert.Equal("SignedAssertionFromManagedIdentity", settings["AzureAd__ClientCredentials__0__SourceType"]);
        Assert.Equal("${webfrontendIdentity.clientId}", settings["AzureAd__ClientCredentials__0__ManagedIdentityClientId"]);
        Assert.Contains("${webfrontendIdentity.id}", Identities("webfrontendApp"));
        Assert.DoesNotContain("${webfrontendIdentity.id}", Identities("apiserviceApp"));

        var credential = Assert.Single(app.Resources.Values,
            r => Text(r, "type") == "azuread:index/applicationFederatedIdentityCredential:ApplicationFederatedIdentityCredential");
        Assert.Equal("${webfrontendIdentity.principalId}", Text(credential, "properties", "subject"));

        string[] Identities(string resource) => ((YamlSequenceNode)app.Resources[resource]["properties"]["identity"]["userAssignedIdentities"])
            .Select(i => i.ToString())
            .ToArray();

        // The API requires the scope that the AppHost declares on its registration.
        var appHost = File.ReadAllText(Path.Combine(app.Directory, $"{app.Name}.AppHost", "AppHost.cs"));
        var scope = Regex.Match(appHost, "WithScope\\(\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(scope);
        assertApiRequiresScope(scope);

        // The scope the frontend asks for starts with the API's Application ID URI.
        Assert.Contains(app.Resources, r => Text(r.Value, "type") == "azuread:index/applicationIdentifierUri:ApplicationIdentifierUri");

        var redirectUris = (YamlSequenceNode)app.Resources["webfrontendEntraApp"]["properties"]["web"]["redirectUris"];
        Assert.Contains("https://webfrontend.${env.defaultDomain}/signin-oidc", redirectUris.Select(u => u.ToString()));
        Assert.Contains(redirectUris, u => Regex.IsMatch(u.ToString(), "^https://localhost:[0-9]+/signin-oidc$"));
    }

    private Task BuildAndPublishAsync(string template, string[]? options = null, string name = "TestApp", Action<PublishedApp>? check = null, int stacks = 1) =>
        WithAppAsync(template, name, options ?? [], async (directory, cancellationToken) =>
        {
            await BuildAsync(directory, $"{name}.slnx", cancellationToken);

            var app = await PublishAsync(directory, cancellationToken, name, stacks);
            Templates.AssertResourceNamesAreSuffixed(template, directory);
            check?.Invoke(app);
        });

    private static async Task<PublishedApp> PublishAsync(string directory, CancellationToken cancellationToken, string name = "TestApp", int stacks = 1)
    {
        var output = Path.Combine(directory, "publish-output");
        var result = await AspireCli.RunAsync(
            directory,
            ["publish", "--apphost", Path.Combine($"{name}.AppHost", $"{name}.AppHost.csproj"), "--output-path", output],
            s_buildTimeout,
            cancellationToken,
            s_parameters);
        Assert.True(result.ExitCode == 0, $"'aspire publish' failed with exit code {result.ExitCode}.{Environment.NewLine}{result.Output}");

        // Each stack's program is in <output>/<stack resource>/pulumi.
        var files = Directory.GetFiles(output, "Pulumi.yaml", SearchOption.AllDirectories);
        Assert.Equal(stacks, files.Length);
        var documents = files.ToDictionary(file => new FileInfo(file).Directory!.Parent!.Name, ReadProgram);
        var programs = documents.ToDictionary(d => d.Key, d => Entries(d.Value["resources"]));
        Assert.All(programs.Values, Assert.NotEmpty);
        return new PublishedApp(name, directory, programs, documents);
    }

    private static YamlMappingNode ReadProgram(string program)
    {
        var yaml = new YamlStream();
        using var reader = File.OpenText(program);
        yaml.Load(reader);
        return (YamlMappingNode)yaml.Documents[0].RootNode;
    }

    private static IReadOnlyDictionary<string, YamlNode> Entries(YamlNode mapping) =>
        ((YamlMappingNode)mapping).ToDictionary(e => e.Key.ToString(), e => e.Value);

    private async Task WithAppAsync(string template, string name, string[] options, Func<string, CancellationToken, Task> test)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var workDirectory = Directory.CreateTempSubdirectory("aspire-tpl-").FullName;
        try
        {
            var directory = Path.Combine(workDirectory, name);
            await hive.CreateAppAsync(template, name, directory, options, cancellationToken);
            Templates.RecordResourceNames(directory, name);
            await test(directory, cancellationToken);
        }
        finally
        {
            await Templates.TryDeleteDirectoryAsync(workDirectory, TestContext.Current.TestOutputHelper);
        }
    }

    /// <summary>Builds with warnings as errors, which includes NuGet's warnings about packages with known vulnerabilities.</summary>
    private static async Task BuildAsync(string directory, string project, CancellationToken cancellationToken)
    {
        var result = await AspireCli.RunDotnetAsync(directory, ["build", project, "-warnaserror"], s_buildTimeout, cancellationToken);
        Assert.True(result.ExitCode == 0, $"'dotnet build' failed with exit code {result.ExitCode}.{Environment.NewLine}{result.Output}");
    }

    /// <summary>The frontend is told where the API's web app is, under both schemes service discovery may ask for.</summary>
    private static void AssertAppServiceReference(PublishedApp app)
    {
        var settings = ((YamlSequenceNode)((YamlMappingNode)((YamlMappingNode)((YamlMappingNode)app.Resources["webfrontendSite"])["properties"])["siteConfig"])["appSettings"])
            .ToDictionary(setting => Text(setting, "name")!, setting => Text(setting, "value"));
        var api = $"https://{Text(app.Resources["apiserviceSite"], "properties", "name")}.azurewebsites.net";

        Assert.Equal(api, settings["services__apiservice__https__0"]);
        Assert.Equal(api, settings["services__apiservice__http__0"]);
    }

    private static string? Text(YamlNode node, params string[] path)
    {
        foreach (var key in path)
        {
            if (node is not YamlMappingNode map || !map.Children.TryGetValue(new YamlScalarNode(key), out node!))
            {
                return null;
            }
        }

        return node.ToString();
    }

    private sealed record PublishedApp(string Name, string Directory, IReadOnlyDictionary<string, IReadOnlyDictionary<string, YamlNode>> Programs,
        IReadOnlyDictionary<string, YamlMappingNode> Documents)
    {
        /// <summary>The resources of an app with one stack.</summary>
        public IReadOnlyDictionary<string, YamlNode> Resources => Programs.Values.Single();

        public IEnumerable<YamlNode> OfType(string type) => Resources.Values.Where(r => Text(r, "type") == type);

        public YamlNode Single(string type) => Assert.Single(OfType(type));
    }
}
