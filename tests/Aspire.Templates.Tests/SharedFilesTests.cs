using System.Xml.Linq;
using Xunit;

namespace Aspire.Templates.Tests;

/// <summary>
/// Each template is a complete copy of an app, because <c>aspire new</c> fetches only the template's folder. Files that
/// templates have in common have a master copy in <c>shared</c>, which <c>scripts/sync-shared.sh</c> copies into them.
/// </summary>
public class SharedFilesTests
{
    private static readonly string s_shared = Path.GetFullPath(Path.Combine(Templates.Directory, "..", "shared"));

    private const string OwnFiles = "own-files.txt";

    [Fact]
    public void SharedFiles_AreTheSameInEveryTemplate()
    {
        var own = File.ReadAllLines(Path.Combine(s_shared, OwnFiles))
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToHashSet(StringComparer.Ordinal);
        var unused = new HashSet<string>(own, StringComparer.Ordinal);
        var problems = new List<string>();

        foreach (var file in Directory.EnumerateFiles(s_shared, "*", SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(s_shared, file).Replace('\\', '/');
            // Left by building or browsing the folder, and ignored by Git.
            if (path == OwnFiles || path.Split('/') is [.., ".DS_Store"] || path.Split('/').Any(part => part is "bin" or "obj"))
            {
                continue;
            }

            var content = File.ReadAllBytes(file);
            var copies = 0;
            foreach (var template in Templates.Names)
            {
                var copy = Path.Combine(Templates.Directory, template, path);
                if (!File.Exists(copy))
                {
                    continue;
                }

                var same = content.AsSpan().SequenceEqual(File.ReadAllBytes(copy));
                if (unused.Remove($"{template}/{path}"))
                {
                    if (same)
                    {
                        problems.Add($"{template}/{path} is the same as shared/{path}: remove it from shared/{OwnFiles}.");
                    }
                }
                else
                {
                    copies++;
                    if (!same)
                    {
                        problems.Add($"{template}/{path} differs from shared/{path}.");
                    }
                }
            }

            if (copies == 0)
            {
                problems.Add($"No template uses shared/{path}.");
            }
        }

        problems.AddRange(unused.Select(entry => $"shared/{OwnFiles} lists {entry}, which is not a copy of a shared file."));
        Assert.True(problems.Count == 0,
            $"Change the file in shared/ and run scripts/sync-shared.sh. When a template has the newer copy, such as after a Dependabot update, run scripts/sync-shared.sh <template> instead, or the old one comes back.{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    /// <summary>The Aspire version has a test of its own, <c>Template_ReplacesTheAspireVersionInItsProjects</c>.</summary>
    [Fact]
    public void Templates_ReferenceOneSheridanVersion()
    {
        var versions = Directory.EnumerateFiles(Templates.Directory, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(file => XDocument.Load(file).Descendants("PackageReference"))
            .Where(reference => ((string)reference.Attribute("Include")!).StartsWith("Sheridan.Aspire.Pulumi", StringComparison.Ordinal))
            .Select(reference => (string?)reference.Attribute("Version"))
            .Distinct()
            .ToArray();

        Assert.Single(versions);
    }
}
