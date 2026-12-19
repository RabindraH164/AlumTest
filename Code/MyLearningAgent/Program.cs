namespace MyLearningAgent;

internal static class Program
{
    private const string Help = """
        MyLearningAgent (run from the repository root)
          build --approve-execution
          plan "<task>" --approve-ai
          review <base-ref> --approve-ai
          pipeline run <branch> --approve-remote
          pipeline review <branch> <pr-number> --approve-remote
          pipeline status <run-id> <expected-sha>
        AI commands send bounded target source/diff to your approved Copilot provider.
        Set MYLEARNINGAGENT_MODEL before AI commands. GitHub login is separate from Copilot entitlement.
        Builds execute project code. Review sessions have no execution or editing tools.
        """;

    private static async Task<int> Main(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        try
        {
            var result = await ExecuteAsync(args, cancellation.Token);
            Console.WriteLine(result);
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation cancelled or timed out; no success is recorded.");
            return 2;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or IOException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Operation failed: {exception.Message}");
            return 1;
        }
    }

    private static async Task<string> ExecuteAsync(string[] args, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args is ["--help"])
        {
            return Help;
        }
        var root = Directory.GetCurrentDirectory();
        if (!File.Exists(Path.Combine(root, "MyLearningAgent.slnx")))
        {
            throw new InvalidOperationException("Run from the MyLearningAgent repository root.");
        }
        var runner = new ProcessRunner(root);
        switch (args)
        {
            case ["build", "--approve-execution"]:
                return await runner.RunAsync("dotnet",
                    ["build", "MyLearningAgent.slnx", "--configuration", "Release"], cancellationToken);
            case ["plan", var task, "--approve-ai"]:
                ArgumentException.ThrowIfNullOrWhiteSpace(task);
                return await new CopilotAgent().RunAsync($"Build plan: {task}",
                    ReviewContext.ReadSource(root), cancellationToken);
            case ["review", var baseRef, "--approve-ai"]:
                return await ReviewAsync(root, runner, baseRef, cancellationToken);
            case ["pipeline", "run", var branch, "--approve-remote"]:
                return await new GitHubPipeline(runner).RunAsync(branch, cancellationToken);
            case ["pipeline", "review", var branch, var pullNumber, "--approve-remote"]:
                return await new GitHubPipeline(runner).ReviewAsync(branch, pullNumber, cancellationToken);
            case ["pipeline", "status", var runId, var expectedSha]:
                return await new GitHubPipeline(runner).StatusAsync(runId, expectedSha, cancellationToken);
            default:
                throw new ArgumentException("Invalid command or missing explicit approval.\n" + Help);
        }
    }

    private static async Task<string> ReviewAsync(string root, ProcessRunner runner, string baseRef,
        CancellationToken cancellationToken)
    {
        var baseSha = (await runner.RunAsync("git",
            ["rev-parse", "--verify", "--end-of-options", $"{baseRef}^{{commit}}"], cancellationToken)).Trim();
        var diff = await runner.RunAsync("git",
            ["--no-pager", "diff", "--no-ext-diff", "--no-textconv", baseSha, "--",
                "Code", ".github", "AGENTS.md", "README.md", "global.json", "MyLearningAgent.slnx", "NuGet.Config"],
            cancellationToken);
        if (string.IsNullOrWhiteSpace(diff))
        {
            throw new InvalidOperationException("No tracked changes against the selected base; stage new files first.");
        }
        return await new CopilotAgent().RunAsync("Read-only code review",
            ReviewContext.ReadSource(root) + $"\nBase SHA: {baseSha}\nDIFF:\n{diff}", cancellationToken);
    }
}
