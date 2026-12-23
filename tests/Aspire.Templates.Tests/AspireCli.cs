using System.Diagnostics;
using System.Text;

namespace Aspire.Templates.Tests;

internal sealed record CliResult(int ExitCode, string StandardOutput, string Output);

/// <summary>
/// Thin wrapper around the Aspire CLI and the .NET CLI. Set the <c>ASPIRE_CLI_PATH</c> environment variable
/// to use an Aspire CLI other than the <c>aspire</c> found on the PATH.
/// </summary>
internal static class AspireCli
{
    private static readonly string[] s_commonArgs = ["--non-interactive", "--nologo"];

    public static string ExecutablePath =>
        Environment.GetEnvironmentVariable("ASPIRE_CLI_PATH") is { Length: > 0 } path ? path : "aspire";

    /// <summary>Runs an Aspire CLI command to completion.</summary>
    public static Task<CliResult> RunAsync(
        string workingDirectory, IEnumerable<string> args, TimeSpan timeout, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment = null) =>
        RunAsync(Start(workingDirectory, args, environment), timeout, cancellationToken);

    /// <summary>Runs a .NET CLI command to completion.</summary>
    public static Task<CliResult> RunDotnetAsync(
        string workingDirectory, IEnumerable<string> args, TimeSpan timeout, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment = null) =>
        RunAsync(new CliProcess("dotnet", workingDirectory, args, environment), timeout, cancellationToken);

    /// <summary>Starts an Aspire CLI command that keeps running.</summary>
    public static CliProcess Start(string workingDirectory, IEnumerable<string> args, IReadOnlyDictionary<string, string>? environment = null) =>
        new(ExecutablePath, workingDirectory, args.Concat(s_commonArgs), environment);

    private static async Task<CliResult> RunAsync(CliProcess startedProcess, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var process = startedProcess;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"'{process.CommandLine}' did not complete within {timeout}.{Environment.NewLine}{process.Output}");
        }

        return new CliResult(process.ExitCode, process.StandardOutput, process.Output);
    }

    /// <summary>
    /// A running CLI process whose stdout and stderr are captured.
    /// Disposing the instance kills the process tree if it is still running.
    /// </summary>
    internal sealed class CliProcess : IDisposable
    {
        private readonly Process _process;
        private readonly StringBuilder _output = new();
        private readonly StringBuilder _standardOutput = new();

        public CliProcess(string fileName, string workingDirectory, IEnumerable<string> args, IReadOnlyDictionary<string, string>? environment = null)
        {
            var startInfo = new ProcessStartInfo(fileName)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                // Run in a separate console so console control events (e.g. Ctrl+C sent by
                // 'aspire stop' to the AppHost) don't reach the test host.
                CreateNoWindow = true,
            };

            foreach (var arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }

            startInfo.Environment["ASPIRE_CLI_TELEMETRY_OPTOUT"] = "true";
            startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true";
            startInfo.Environment["DOTNET_NOLOGO"] = "true";
            // Avoid lingering build processes that hold files in the temporary project directory.
            startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
            startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";

            foreach (var (name, value) in environment ?? new Dictionary<string, string>())
            {
                startInfo.Environment[name] = value;
            }

            CommandLine = $"{Path.GetFileNameWithoutExtension(fileName)} {string.Join(' ', startInfo.ArgumentList)}";

            _process = new Process { StartInfo = startInfo };
            _process.OutputDataReceived += (_, e) => Append(e.Data, isStandardOutput: true);
            _process.ErrorDataReceived += (_, e) => Append(e.Data, isStandardOutput: false);
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
            _process.StandardInput.Close();
        }

        public string CommandLine { get; }

        public bool HasExited => _process.HasExited;

        public int ExitCode => _process.ExitCode;

        /// <summary>
        /// Interleaved stdout and stderr.
        /// </summary>
        public string Output
        {
            get
            {
                lock (_output)
                {
                    return _output.ToString();
                }
            }
        }

        public string StandardOutput
        {
            get
            {
                lock (_output)
                {
                    return _standardOutput.ToString();
                }
            }
        }

        public Task WaitForExitAsync(CancellationToken cancellationToken) => _process.WaitForExitAsync(cancellationToken);

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(TimeSpan.FromSeconds(30));
                }
            }
            catch (InvalidOperationException)
            {
                // The process already exited.
            }

            _process.Dispose();
        }

        private void Append(string? line, bool isStandardOutput)
        {
            if (line is null)
            {
                return;
            }

            lock (_output)
            {
                _output.AppendLine(line);
                if (isStandardOutput)
                {
                    _standardOutput.AppendLine(line);
                }
            }
        }
    }
}
