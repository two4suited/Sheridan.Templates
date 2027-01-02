using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace Aspire.Templates.Tests;

/// <summary>
/// For each template in the repository's <c>templates</c> directory, creates an app with
/// <c>aspire new</c>, checks its solution file, runs it with <c>aspire run</c>, verifies it starts without errors,
/// and opens its pages.
/// </summary>
public class TemplateRunTests(TemplateHive hive)
{
    private static readonly TimeSpan s_newTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan s_commandTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_settleTime = TimeSpan.FromSeconds(5);

    private const string ApiClientId = "11111111-1111-1111-1111-111111111111";
    private const string FrontendClientId = "22222222-2222-2222-2222-222222222222";

    /// <summary>What the READMEs of the Entra and AI chat templates tell people to put in the user secrets. Other templates ignore it.</summary>
    private static readonly Dictionary<string, string> s_localSettings = new()
    {
        ["Entra__apiservice-entra__ClientId"] = ApiClientId,
        ["Entra__webfrontend-entra__ClientId"] = FrontendClientId,
        ["Entra__webfrontend-entra__ClientSecret"] = "test-secret",
        ["ConnectionStrings__chat"] = ChatConnectionString,
    };

    /// <summary>A model for the chat that is never called: it only has to be set. Other templates ignore it.</summary>
    private const string ChatConnectionString = "Endpoint=http://localhost:1/v1/;Key=unused;Model=dummy";

    public static TheoryData<string> AllTemplates() => new(Templates.Names);

    [Theory]
    [MemberData(nameof(AllTemplates))]
    public async Task TemplateCreatesAppThatRunsWithoutErrors(string template)
    {
        // The databases, the storage and the Service Bus emulator of these templates are containers in local runs.
        if (template is "aspire-postgres-pulumi-starter" or "aspire-servicebus-pulumi-starter" or "aspire-cosmos-pulumi-starter" or "aspire-multistack-pulumi-starter" or "aspire-private-network-pulumi-starter")
        {
            Assert.SkipUnless(await Templates.IsDockerAvailableAsync(), "Docker is not running.");
        }

        await RunAppAsync(template, []);
    }

    /// <summary>
    /// The Redis cache is a container in local runs. <c>aspire new</c> has no arguments for the options of a template, so
    /// these apps are created with <c>dotnet new</c>.
    /// </summary>
    [Theory]
    [InlineData("aspire-azure-pulumi-starter")]
    [InlineData("aspire-aks-pulumi-starter")]
    [InlineData("aspire-postgres-pulumi-starter")]
    public async Task TemplateWithRedisCacheRunsWithoutErrors(string template)
    {
        Assert.SkipUnless(await Templates.IsDockerAvailableAsync(), "Docker is not running.");
        await RunAppAsync(template, ["--use-redis-cache"]);
    }

    /// <summary>
    /// Without HTTPS the AppHost has only the <c>http</c> profile, which Aspire refuses to start unless the profile allows it.
    /// The empty template is enough: the profile is the same in every template.
    /// </summary>
    [Fact]
    public Task AppWithoutHttpsRunsWithoutErrors() => RunAppAsync("aspire-pulumi-empty", ["--no-https"]);

    /// <summary>
    /// <c>aspire run</c> builds the AppHost and then, with <c>-mt</c>, each project. The other tests turn off the MSBuild
    /// server and node reuse, which hides failures that only happen when the second build reuses the first one's process.
    /// </summary>
    [Fact]
    public async Task TypeSpecAppBuildsAsAspireRunDoesWithTheBuildServer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper!;
        var workDirectory = Directory.CreateTempSubdirectory("aspire-tpl-").FullName;
        var projectDirectory = Path.Combine(workDirectory, "TestApp");
        var serverOn = new Dictionary<string, string>
        {
            ["MSBUILDDISABLENODEREUSE"] = "0",
            ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "1",
            // Its own servers, so that the shutdown below leaves those of other builds alone.
            ["MSBUILDNODEHANDSHAKESALT"] = Guid.NewGuid().ToString("N"),
        };

        async Task BuildAsync(params string[] args)
        {
            var result = await AspireCli.RunDotnetAsync(projectDirectory, ["build", .. args], s_newTimeout, cancellationToken, serverOn);
            Assert.True(result.ExitCode == 0, $"'dotnet build {string.Join(' ', args)}' failed.{Environment.NewLine}{result.Output}");
        }

        try
        {
            await hive.CreateAppAsync("aspire-typespec-pulumi-starter", "TestApp", projectDirectory, [], cancellationToken);
            await BuildAsync("TestApp.AppHost/TestApp.AppHost.csproj");
            await BuildAsync("TestApp.Spec/TestApp.Spec.csproj", "-mt");
        }
        finally
        {
            await AspireCli.RunDotnetAsync(workDirectory, ["build-server", "shutdown", "--msbuild"], s_commandTimeout, CancellationToken.None, serverOn);
            await Templates.TryDeleteDirectoryAsync(workDirectory, output);
        }
    }

    private async Task RunAppAsync(string template, string[] options)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper!;

        var workDirectory = Directory.CreateTempSubdirectory("aspire-tpl-").FullName;
        var projectDirectory = Path.Combine(workDirectory, "TestApp");

        try
        {
            if (options.Length > 0)
            {
                await hive.CreateAppAsync(template, "TestApp", projectDirectory, options, cancellationToken);
            }
            else
            {
                await CreateAppWithAspireNewAsync(template, workDirectory, projectDirectory, cancellationToken);
            }

            Templates.AssertSolutionListsAllProjects(projectDirectory, "TestApp");
            Templates.RecordResourceNames(projectDirectory, "TestApp");

            var appHost = ResolveAppHost(projectDirectory);

            using var run = AspireCli.Start(projectDirectory, ["run", "--isolated", "--apphost", appHost], s_localSettings);
            try
            {
                // The empty template has no resources to wait for in a local run, only the dashboard.
                if (template == "aspire-pulumi-empty")
                {
                    await AssertDashboardAnswersAsync(run, projectDirectory, appHost, cancellationToken);
                    await AssertNoErrorLogsAsync(projectDirectory, appHost, cancellationToken);
                    Templates.AssertResourceNamesAreSuffixed(template, projectDirectory);
                    return;
                }

                await WaitForAllResourcesToStartAsync(run, projectDirectory, appHost, cancellationToken);

                // Give the resources a moment to flush telemetry and surface any errors that occur right after startup.
                await Task.Delay(s_settleTime, cancellationToken);

                var resources = await DescribeAsync(projectDirectory, appHost, cancellationToken);
                Assert.NotNull(resources);
                var notReady = resources.Where(r => !r.IsReady).ToArray();
                Assert.True(notReady.Length == 0, $"Resources did not stay running after startup:{Environment.NewLine}{Format(notReady)}");

                await AssertPagesWorkAsync(template, resources, cancellationToken);

                await AssertNoErrorLogsAsync(projectDirectory, appHost, cancellationToken);

                // A local run has resources that publishing doesn't, such as the containers of the databases.
                Templates.AssertResourceNamesAreSuffixed(template, projectDirectory);
            }
            finally
            {
                await StopAsync(run, projectDirectory, appHost);
                output.WriteLine($"--- {run.CommandLine} ---");
                output.WriteLine(run.Output);
            }
        }
        finally
        {
            await Templates.TryDeleteDirectoryAsync(workDirectory, output);
        }
    }

    private static async Task CreateAppWithAspireNewAsync(string template, string workDirectory, string projectDirectory, CancellationToken cancellationToken)
    {
        var newResult = await AspireCli.RunAsync(
            workDirectory,
            [
                "new",
                "--template-path", Path.Combine(Templates.Directory, template),
                "--name", "TestApp",
                "--output", projectDirectory,
                "--suppress-agent-init",
                "--use-config-source", "false",
            ],
            s_newTimeout,
            cancellationToken);
        TestContext.Current.TestOutputHelper!.WriteLine(newResult.Output);
        Assert.True(newResult.ExitCode == 0, $"'aspire new' failed with exit code {newResult.ExitCode}.{Environment.NewLine}{newResult.Output}");
    }

    private static async Task AssertPagesWorkAsync(string template, IReadOnlyList<ResourceStatus> resources, CancellationToken cancellationToken)
    {
        if (template == "aspire-react-pulumi-starter")
        {
            await AssertReactPagesWorkAsync(resources, cancellationToken);
            return;
        }

        var frontend = resources.Single(r => r.Name == "webfrontend");
        Assert.True(frontend.HttpsUrl is not null, "The frontend has no HTTPS address.");

        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(frontend.HttpsUrl), Timeout = TimeSpan.FromSeconds(60) };

        // The Entra templates have no public page: they send the browser to the Microsoft sign-in page.
        if (template is "aspire-entra-pulumi-starter" or "aspire-typespec-entra-pulumi-starter")
        {
            using var response = await client.GetAsync("/", cancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("login.microsoftonline.com", response.Headers.Location?.Host);

            // The AppHost passes its settings for local runs on to the frontend.
            Assert.Equal("test-secret", (string?)frontend.Environment?["AzureAd__ClientSecret"]);
            Assert.Equal($"api://{ApiClientId}/access_as_user", (string?)frontend.Environment?["DownstreamApis__apiservice-entra__Scopes__0"]);
            Assert.Contains($"client_id={FrontendClientId}", response.Headers.Location!.Query, StringComparison.Ordinal);

            // Signing in asks for a scope of the API. A scope of the frontend's own registration is refused (AADSTS650057).
            var signInScope = template == "aspire-typespec-entra-pulumi-starter" ? "access_as_user" : ".default";
            Assert.Contains($"api://{ApiClientId}/{signInScope}", Uri.UnescapeDataString(response.Headers.Location.Query), StringComparison.Ordinal);

            // API tools load the OpenAPI document without signing in.
            var api = resources.Single(r => r.Name == "apiservice");
            Assert.True(api.HttpsUrl is not null, "The API has no HTTPS address.");
            Assert.Contains("\"openapi\"", await client.GetStringAsync(new Uri(new Uri(api.HttpsUrl), "/openapi/v1.json"), cancellationToken), StringComparison.Ordinal);

            // Signing in needs a tenant, so the round trip ends here: the API takes no call without a token.
            var dataPath = template == "aspire-typespec-entra-pulumi-starter" ? "/todos" : "/weatherforecast";
            using var anonymous = await client.GetAsync(new Uri(new Uri(api.HttpsUrl), dataPath), cancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            return;
        }

        // The AppHost passes the chat's connection string on to the frontend, which then shows the chat.
        if (template == "aspire-ai-chat-pulumi-starter")
        {
            Assert.Equal(ChatConnectionString, (string?)frontend.Environment?["ConnectionStrings__chat"]);
            Assert.Contains("aria-label=\"Message\"", await client.GetStringAsync("/", cancellationToken), StringComparison.Ordinal);
            return;
        }

        Assert.Contains("Hello, world!", await client.GetStringAsync("/", cancellationToken), StringComparison.Ordinal);

        if (template == "aspire-servicebus-pulumi-starter")
        {
            await AssertOrderIsProcessedAsync(client, resources, cancellationToken);
        }

        // The data page shows what the API returned, or an error.
        var (path, expected) = template switch
        {
            "aspire-typespec-pulumi-starter" => ("/todos", "Edit main.tsp"),
            // A sample to-do that the API has written to Cosmos DB and read back.
            "aspire-cosmos-pulumi-starter" => ("/todos", "Run it with the Cosmos DB emulator"),
            _ => ("/weather", "<td>"),
        };
        Assert.Contains(expected, await client.GetStringAsync(path, cancellationToken), StringComparison.Ordinal);

        // The temperatures are random, so the API only answers the same twice when it reads back what it stored.
        if (template == "aspire-multistack-pulumi-starter")
        {
            var api = resources.Single(r => r.Name == "apiservice");
            Assert.True(api.HttpsUrl is not null, "The API has no HTTPS address.");
            var forecast = new Uri(new Uri(api.HttpsUrl), "/weatherforecast");
            Assert.Equal(await client.GetStringAsync(forecast, cancellationToken), await client.GetStringAsync(forecast, cancellationToken));
        }
    }

    /// <summary>Sends an order to the API, and waits for the frontend to show that the worker has handled it.</summary>
    private static async Task AssertOrderIsProcessedAsync(HttpClient client, IReadOnlyList<ResourceStatus> resources, CancellationToken cancellationToken)
    {
        var api = resources.Single(r => r.Name == "apiservice");
        Assert.True(api.HttpsUrl is not null, "The API has no HTTPS address.");

        var item = Guid.NewGuid().ToString();
        using var accepted = await client.PostAsJsonAsync(new Uri(new Uri(api.HttpsUrl), "/orders"), new { item }, cancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);

        var processed = new Regex($@"<td>{item}</td>\s*<td>Processed</td>");
        var stopwatch = Stopwatch.StartNew();
        string page;
        while (!processed.IsMatch(page = await client.GetStringAsync("/orders", cancellationToken)))
        {
            Assert.True(stopwatch.Elapsed < TimeSpan.FromMinutes(1), $"The order was not processed:{Environment.NewLine}{page}");
            await Task.Delay(s_pollInterval, cancellationToken);
        }
    }

    /// <summary>The Vite dev server serves the page over HTTP, and forwards the data requests of the page to the API.</summary>
    private static async Task AssertReactPagesWorkAsync(IReadOnlyList<ResourceStatus> resources, CancellationToken cancellationToken)
    {
        var frontend = resources.Single(r => r.Name == "webfrontend");
        Assert.True(frontend.HttpUrl is not null, "The frontend has no HTTP address.");

        using var client = new HttpClient { BaseAddress = new Uri(frontend.HttpUrl), Timeout = TimeSpan.FromSeconds(60) };

        // The page is rendered in the browser, so check that its script compiles and that the API answers through it.
        Assert.Contains("<div id=\"root\">", await client.GetStringAsync("/", cancellationToken), StringComparison.Ordinal);
        Assert.Contains("/api/weatherforecast", await client.GetStringAsync("/src/App.tsx", cancellationToken), StringComparison.Ordinal);
        Assert.Contains("\"temperatureC\"", await client.GetStringAsync("/api/weatherforecast", cancellationToken), StringComparison.Ordinal);
    }

    private static string ResolveAppHost(string projectDirectory)
    {
        var configPath = Path.Combine(projectDirectory, "aspire.config.json");
        if (File.Exists(configPath) &&
            JsonNode.Parse(File.ReadAllText(configPath))?["appHost"]?["path"]?.GetValue<string>() is { Length: > 0 } appHostPath)
        {
            return Path.GetFullPath(Path.Combine(projectDirectory, appHostPath));
        }

        return projectDirectory;
    }

    private static async Task WaitForAllResourcesToStartAsync(AspireCli.CliProcess run, string projectDirectory, string appHost, CancellationToken cancellationToken)
    {
        var timeout = GetStartupTimeout();
        var stopwatch = Stopwatch.StartNew();
        var lastStatus = "AppHost not running yet.";

        while (true)
        {
            Assert.False(run.HasExited, $"'aspire run' exited with code {(run.HasExited ? run.ExitCode : 0)} before all resources started.{Environment.NewLine}{run.Output}");

            var resources = await DescribeAsync(projectDirectory, appHost, cancellationToken);
            if (resources is { Count: > 0 })
            {
                var failed = resources.Where(r => r.IsFailed).ToArray();
                Assert.True(failed.Length == 0, $"Resources failed to start:{Environment.NewLine}{Format(failed)}{Environment.NewLine}{run.Output}");

                if (resources.All(r => r.IsReady))
                {
                    return;
                }

                lastStatus = Format(resources);
            }

            Assert.True(stopwatch.Elapsed < timeout, $"Resources did not start within {timeout}. Last status:{Environment.NewLine}{lastStatus}{Environment.NewLine}{run.Output}");

            await Task.Delay(s_pollInterval, cancellationToken);
        }
    }

    private static async Task AssertDashboardAnswersAsync(AspireCli.CliProcess run, string projectDirectory, string appHost, CancellationToken cancellationToken)
    {
        var timeout = GetStartupTimeout();
        var stopwatch = Stopwatch.StartNew();
        // `aspire ps` may give the path through other links, so compare the part inside the temporary folder.
        var workDirectory = Path.GetDirectoryName(projectDirectory)!;
        var suffix = Path.GetRelativePath(Path.GetDirectoryName(workDirectory)!, appHost);
        string? dashboard;
        IReadOnlyList<ResourceStatus>? resources = null;
        while (true)
        {
            var result = await AspireCli.RunAsync(projectDirectory, ["ps", "--format", "Json"], s_commandTimeout, cancellationToken);
            dashboard = (ParseJson(result.StandardOutput) as JsonArray)?
                .OfType<JsonObject>()
                .Where(host => ((string?)host["appHostPath"])?.EndsWith(suffix, StringComparison.Ordinal) == true)
                .Select(host => (string?)host["dashboardUrl"])
                .FirstOrDefault();
            if (dashboard is not null && (resources = await DescribeAsync(projectDirectory, appHost, cancellationToken)) is not null)
            {
                break;
            }

            Assert.False(run.HasExited, $"'aspire run' exited before the dashboard was up.{Environment.NewLine}{run.Output}");
            Assert.True(stopwatch.Elapsed < timeout, $"The dashboard was not up within {timeout}.{Environment.NewLine}{run.Output}");
            await Task.Delay(s_pollInterval, cancellationToken);
        }

        Assert.True(resources.Count == 0, $"Expected no resources:{Environment.NewLine}{Format(resources)}");

        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        using var response = await client.GetAsync(dashboard, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<IReadOnlyList<ResourceStatus>?> DescribeAsync(string projectDirectory, string appHost, CancellationToken cancellationToken)
    {
        var result = await AspireCli.RunAsync(projectDirectory, ["describe", "--apphost", appHost, "--format", "Json"], s_commandTimeout, cancellationToken);
        if (result.ExitCode != 0 || ParseJson(result.StandardOutput)?["resources"] is not JsonArray resources)
        {
            return null;
        }

        return resources
            .OfType<JsonObject>()
            // The Azure Managed Redis resource never reports a state in local runs, only its container does.
            .Where(r => (string?)r["displayName"] != "cache")
            .Select(r => new ResourceStatus(
                (string?)r["displayName"] ?? (string?)r["name"] ?? "<unknown>",
                (string?)r["state"],
                (string?)r["healthStatus"],
                (int?)r["exitCode"],
                (r["urls"] as JsonArray)?.OfType<JsonObject>().Select(u => (string?)u["url"]).FirstOrDefault(u => u?.StartsWith("https://", StringComparison.Ordinal) == true),
                r["environment"] as JsonObject,
                (r["urls"] as JsonArray)?.OfType<JsonObject>().Select(u => (string?)u["url"]).FirstOrDefault(u => u?.StartsWith("http://localhost:", StringComparison.Ordinal) == true)))
            .ToArray();
    }

    private static async Task AssertNoErrorLogsAsync(string projectDirectory, string appHost, CancellationToken cancellationToken)
    {
        var errorLogs = await GetErrorLogsAsync(projectDirectory, appHost, cancellationToken);
        Assert.True(errorLogs.Count == 0, $"Resources logged errors during startup:{Environment.NewLine}{string.Join(Environment.NewLine, errorLogs)}");
    }

    private static async Task<IReadOnlyList<string>> GetErrorLogsAsync(string projectDirectory, string appHost, CancellationToken cancellationToken)
    {
        var result = await AspireCli.RunAsync(projectDirectory, ["otel", "logs", "--apphost", appHost, "--severity", "Error", "--format", "Json"], s_commandTimeout, cancellationToken);
        Assert.True(result.ExitCode == 0, $"'aspire otel logs' failed with exit code {result.ExitCode}.{Environment.NewLine}{result.Output}");

        var logs = ParseJson(result.StandardOutput) as JsonArray;
        Assert.True(logs is not null, $"Unexpected 'aspire otel logs' output:{Environment.NewLine}{result.Output}");

        return logs
            .OfType<JsonObject>()
            .Select(l => $"[{(string?)l["resourceName"]}] {(string?)l["severity"]}: {(string?)l["message"]}")
            .ToArray();
    }

    private static async Task StopAsync(AspireCli.CliProcess run, string projectDirectory, string appHost)
    {
        if (run.HasExited)
        {
            return;
        }

        try
        {
            await AspireCli.RunAsync(projectDirectory, ["stop", "--apphost", appHost], s_commandTimeout, CancellationToken.None);
            using var cts = new CancellationTokenSource(s_commandTimeout);
            await run.WaitForExitAsync(cts.Token);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // Disposing the process kills the remaining process tree.
        }
    }

    private static JsonNode? ParseJson(string output)
    {
        // Tolerate any status lines written before the JSON payload.
        var lines = output.Split('\n');
        var start = Array.FindIndex(lines, l => l.TrimStart() is ['{' or '[', ..]);
        return start < 0 ? null : JsonNode.Parse(string.Join('\n', lines[start..]));
    }

    private static TimeSpan GetStartupTimeout() =>
        int.TryParse(Environment.GetEnvironmentVariable("ASPIRE_TEMPLATE_TESTS_STARTUP_TIMEOUT_SECONDS"), out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromMinutes(5);

    private static string Format(IEnumerable<ResourceStatus> resources) =>
        string.Join(Environment.NewLine, resources.Select(r => $"  {r}"));

    private sealed record ResourceStatus(string Name, string? State, string? HealthStatus, int? ExitCode, string? HttpsUrl, JsonObject? Environment, string? HttpUrl)
    {
        private bool HasExited => State is "Exited" or "Finished";

        public bool IsFailed => State is "FailedToStart" or "RuntimeUnhealthy" || (HasExited && ExitCode != 0);

        public bool IsReady => (State == "Running" && HealthStatus is null or "Healthy") || (HasExited && ExitCode == 0);

        public override string ToString() =>
            $"{Name}: state={State ?? "<none>"}, health={HealthStatus ?? "<none>"}{(ExitCode is { } code ? $", exitCode={code}" : "")}";
    }
}
