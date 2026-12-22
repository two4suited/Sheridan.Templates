using Aspire.Templates.Tests;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: AssemblyFixture(typeof(TemplateHive))]

// The apps have to start within a time limit, which they may miss while other tests are building.
[assembly: Parallelization(Mode = ParallelMode.None)]

namespace Aspire.Templates.Tests;

/// <summary>
/// Installs the templates from the repository apart from the ones installed on the machine, so that tests can create
/// apps from them with <c>dotnet new</c>.
/// </summary>
public sealed class TemplateHive : IAsyncLifetime
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(5);

    private readonly string _directory = Directory.CreateTempSubdirectory("aspire-tpl-hive-").FullName;

    public async ValueTask InitializeAsync()
    {
        foreach (var template in Templates.Names)
        {
            await RunAsync(["new", "install", Path.Combine(Templates.Directory, template)], CancellationToken.None);
        }
    }

    /// <summary>Creates an app, and checks its solution file.</summary>
    public async Task CreateAppAsync(string template, string name, string projectDirectory, string[] options, CancellationToken cancellationToken)
    {
        await RunAsync(["new", template, "--name", name, "--output", projectDirectory, "--skipRestore", .. options], cancellationToken);
        Templates.AssertSolutionListsAllProjects(projectDirectory, name);
    }

    public async ValueTask DisposeAsync() => await Templates.TryDeleteDirectoryAsync(_directory, output: null);

    private async Task RunAsync(string[] args, CancellationToken cancellationToken)
    {
        var result = await AspireCli.RunDotnetAsync(_directory, [.. args, "--debug:custom-hive", _directory], s_timeout, cancellationToken);
        Assert.True(result.ExitCode == 0, $"'dotnet {string.Join(' ', args)}' failed with exit code {result.ExitCode}.{Environment.NewLine}{result.Output}");
    }
}
