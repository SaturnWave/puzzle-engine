using System;
using System.Diagnostics;
using System.IO;

namespace PuzzleCore.Tests.Support
{
    /// <summary>Runs the built CLI, which the test project references, in its own process, as a user does.</summary>
    internal static class CliProcess
    {
        public static CliResult Run(params string[] arguments) => RunWithInput(string.Empty, arguments);

        /// <summary>The CLI with <paramref name="input"/> typed on its standard input, which is then closed.</summary>
        public static CliResult RunWithInput(string input, params string[] arguments)
        {
            string host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path ? path : "dotnet";
            var start = new ProcessStartInfo(host)
            {
                WorkingDirectory = Path.GetTempPath(),
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "PuzzleCore.Cli.dll"));
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + host);
            System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
            process.StandardInput.Write(input);
            process.StandardInput.Close();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return new CliResult(process.ExitCode, output + errors.Result);
        }
    }

    /// <summary>The exit code and everything the run printed, standard error after standard output.</summary>
    internal sealed record CliResult(int ExitCode, string Output);
}
