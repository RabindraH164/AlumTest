using System.Diagnostics;
using System.Text;

namespace MyLearningAgent;

public sealed class ProcessRunner(string workingDirectory)
{
    public const int MaxOutputCharacters = 500_000;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(10);

    public async Task<string> RunAsync(string executable, IEnumerable<string> arguments,
        CancellationToken cancellationToken)
    {
        if (executable is not ("git" or "dotnet" or "gh"))
        {
            throw new ArgumentException("Only git, dotnet and gh are permitted.", nameof(executable));
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CommandTimeout);
        timeout.Token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        process.Start();
        try
        {
            var output = ReadBoundedAsync(process.StandardOutput, timeout);
            var error = ReadBoundedAsync(process.StandardError, timeout);
            await Task.WhenAll(output, error, process.WaitForExitAsync(timeout.Token));
            var standardOutput = await output;
            var standardError = await error;
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"{executable} exited with code {process.ExitCode}.\n{standardError}\n{standardOutput}");
            }
            return standardOutput + standardError;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationTokenSource cancellation)
    {
        var result = new StringBuilder();
        var buffer = new char[4096];
        while (true)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(), cancellation.Token);
            if (count == 0)
            {
                return result.ToString();
            }
            if (result.Length + count > MaxOutputCharacters)
            {
                cancellation.Cancel();
                throw new InvalidOperationException("Command output exceeds the configured limit.");
            }
            result.Append(buffer, 0, count);
        }
    }
}
