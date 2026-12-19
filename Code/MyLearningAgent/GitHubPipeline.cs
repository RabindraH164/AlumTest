using System.Globalization;
using System.Text.Json;

namespace MyLearningAgent;

public sealed class GitHubPipeline(ProcessRunner runner)
{
    public const string Repository = "RabindraH164/AlumTest";
    public const string Workflow = "build.yml";

    public Task<string> RunAsync(string branch, CancellationToken cancellationToken)
    {
        return DispatchAsync(branch, null, cancellationToken);
    }

    public Task<string> ReviewAsync(string branch, string pullNumber, CancellationToken cancellationToken)
    {
        if (ValidatePositiveNumber(pullNumber, nameof(pullNumber)) > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pullNumber), "PR number exceeds the supported range.");
        }
        return DispatchAsync(branch, pullNumber, cancellationToken);
    }

    private async Task<string> DispatchAsync(string branch, string? pullNumber, CancellationToken cancellationToken)
    {
        await runner.RunAsync("git", ["check-ref-format", "--branch", branch], cancellationToken);
        var expectedSha = (await runner.RunAsync("gh",
            ["api", $"repos/{Repository}/commits/{Uri.EscapeDataString(branch)}", "--jq", ".sha"],
            cancellationToken)).Trim();
        var arguments = new List<string>
        {
            "api", "--method", "POST", $"repos/{Repository}/actions/workflows/{Workflow}/dispatches",
            "-f", $"ref={branch}", "-F", "return_run_details=true"
        };
        if (pullNumber is not null)
        {
            arguments.AddRange(["-f", $"inputs[copilot_review_pr]={pullNumber}"]);
        }
        var result = await runner.RunAsync("gh", arguments, cancellationToken);
        using var response = JsonDocument.Parse(result);
        if (!response.RootElement.TryGetProperty("workflow_run_id", out var id))
        {
            throw new InvalidOperationException(
                "Dispatch did not return a run ID. Check GitHub before retrying; a build may already be running.");
        }
        return $"Dispatched run {id.GetInt64()} for {expectedSha}.\n" +
            $"Verify with: pipeline status {id.GetInt64()} {expectedSha}";
    }

    public async Task<string> StatusAsync(string runId, string expectedSha, CancellationToken cancellationToken)
    {
        ValidatePositiveNumber(runId, nameof(runId));
        if (expectedSha.Length != 40 || !expectedSha.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Expected SHA must be a complete 40-character commit SHA.", nameof(expectedSha));
        }
        var result = await runner.RunAsync("gh", ["run", "view", runId, "--repo", Repository,
            "--json", "databaseId,headSha,status,conclusion,url,workflowName"], cancellationToken);
        using var response = JsonDocument.Parse(result);
        if (!string.Equals(response.RootElement.GetProperty("headSha").GetString(), expectedSha,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Workflow head SHA does not match the requested revision.");
        }
        return result;
    }

    private static long ValidatePositiveNumber(string value, string parameterName)
    {
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
        {
            throw new ArgumentException("Identifier must be a positive integer.", parameterName);
        }
        return number;
    }
}
