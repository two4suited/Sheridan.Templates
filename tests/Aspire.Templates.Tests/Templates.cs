using System.Diagnostics;
using System.Reflection;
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
