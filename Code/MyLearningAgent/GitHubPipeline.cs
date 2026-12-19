using System.Globalization;
using System.Text.Json;

namespace MyLearningAgent;

public sealed class GitHubPipeline(ProcessRunner runner)
{
    public const string Repository = "RabindraH164/AlumTest";
    public const string Workflow = "build.yml";

    public async Task<string> RunAsync(string branch, CancellationToken cancellationToken)
    {
        await runner.RunAsync("git", ["check-ref-format", "--branch", branch], cancellationToken);
        var expectedSha = (await runner.RunAsync("gh",
            ["api", $"repos/{Repository}/commits/{Uri.EscapeDataString(branch)}", "--jq", ".sha"],
            cancellationToken)).Trim();
        var result = await runner.RunAsync("gh",
            ["api", "--method", "POST", $"repos/{Repository}/actions/workflows/{Workflow}/dispatches",
                "-f", $"ref={branch}", "-F", "return_run_details=true"], cancellationToken);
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
        if (!long.TryParse(runId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            throw new ArgumentException("Run ID must be a positive integer.", nameof(runId));
        }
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
}
