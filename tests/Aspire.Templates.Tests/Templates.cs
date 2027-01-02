using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Aspire.Templates.Tests;

/// <summary>The templates in the repository's <c>templates</c> directory, and checks shared by the tests.</summary>
internal static class Templates
{
    public static string Directory { get; } = typeof(Templates).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "TemplatesDirectory").Value!;

    public static string[] Names { get; } = System.IO.Directory.EnumerateDirectories(Directory)
        .Where(dir => File.Exists(Path.Combine(dir, ".template.config", "template.json")))
        .Select(dir => Path.GetFileName(dir))
        .Order(StringComparer.Ordinal)
        .ToArray();

    public static async Task<bool> IsDockerAvailableAsync()
    {
        try
        {
            using var docker = Process.Start(new ProcessStartInfo("docker", ["info"]) { RedirectStandardOutput = true, RedirectStandardError = true });
            await Task.WhenAll(docker!.StandardOutput.ReadToEndAsync(), docker.StandardError.ReadToEndAsync());
            await docker.WaitForExitAsync();
            return docker.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private const string ResourceNamesFile = "resource-names.txt";

    /// <summary>Makes the AppHost of an app write the names of its resources, other than its stacks, when it starts.</summary>
    public static void RecordResourceNames(string projectDirectory, string name)
    {
        const string run = "builder.Build().Run();";
        var appHost = Path.Combine(projectDirectory, $"{name}.AppHost", "AppHost.cs");
        var source = File.ReadAllText(appHost);
        Assert.Contains(run, source, StringComparison.Ordinal);
        var record = $"""File.WriteAllLines(@"{Path.Combine(projectDirectory, ResourceNamesFile)}", builder.Resources.Where(r => r.GetType().Name != "PulumiStackResource").Select(r => r.Name));""";
        File.WriteAllText(appHost, source.Replace(run, record + Environment.NewLine + run, StringComparison.Ordinal));
    }

    /// <summary>
    /// The Pulumi stack is named after the app, and Aspire refuses two resources with one name, so <c>template.json</c> adds
    /// a suffix to the stack name of an app that is named like a resource. Checks that it does so for every resource that
    /// the app had when its AppHost last started.
    /// </summary>
    public static void AssertResourceNamesAreSuffixed(string template, string projectDirectory)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(Directory, template, ".template.config", "template.json")))!;
        var transform = (string)json["symbols"]!["stackName"]!["valueTransform"]!;
        Assert.Contains("suffixIfResourceName", json["forms"]![transform]!["steps"]!.AsArray().Select(step => (string?)step));

        var pattern = new Regex((string)json["forms"]!["suffixIfResourceName"]!["pattern"]!);
        var missing = File.ReadAllLines(Path.Combine(projectDirectory, ResourceNamesFile))
            // Aspire's own, which no app can be named like.
            .Where(resource => !resource.StartsWith("__", StringComparison.Ordinal) && !pattern.IsMatch(resource))
            .ToArray();
        Assert.True(missing.Length == 0,
            $"Add these resources to the pattern of suffixIfResourceName in templates/{template}/.template.config/template.json: {string.Join(", ", missing)}");
    }

    public static void AssertSolutionListsAllProjects(string projectDirectory, string name)
    {
        var solutionPath = Path.Combine(projectDirectory, $"{name}.slnx");
        Assert.True(File.Exists(solutionPath), $"The template did not create '{solutionPath}'.");

        var listed = XDocument.Load(solutionPath)
            .Descendants("Project")
            .Select(p => (string)p.Attribute("Path")!)
            .Order(StringComparer.Ordinal);
        var created = System.IO.Directory.EnumerateFiles(projectDirectory, "*.csproj", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(projectDirectory, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

        Assert.Equal(created, listed);
    }

    public static async Task TryDeleteDirectoryAsync(string path, ITestOutputHelper? output)
    {
        // Resource processes can take a while to exit after the AppHost stops and may hold files open until then.
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                System.IO.Directory.Delete(path, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (stopwatch.Elapsed > TimeSpan.FromMinutes(2))
                {
                    output?.WriteLine($"Failed to delete '{path}': {ex.Message}");
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
    }
}
