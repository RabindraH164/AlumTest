using MyLearningAgent;

if (args is ["--large-output"])
{
    Console.Write(new string('x', ProcessRunner.MaxOutputCharacters + 1));
    return 0;
}
if (args is ["--wait"])
{
    await Task.Delay(Timeout.InfiniteTimeSpan);
    return 0;
}

var failures = new List<string>();
var totalChecks = 0;
await CheckAsync("Process failure is not success", async () =>
{
    await ExpectAsync<InvalidOperationException>(() => new ProcessRunner(Directory.GetCurrentDirectory())
        .RunAsync("git", ["--definitely-invalid-option"], CancellationToken.None));
});
await CheckAsync("Non-allow-listed executable is rejected", async () =>
{
    await ExpectAsync<ArgumentException>(() => new ProcessRunner(Directory.GetCurrentDirectory())
        .RunAsync("powershell", [], CancellationToken.None));
});
await CheckAsync("Cancellation propagates", async () =>
{
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    await ExpectAsync<OperationCanceledException>(() => new ProcessRunner(Directory.GetCurrentDirectory())
        .RunAsync("git", ["status"], cancelled.Token));
});
await CheckAsync("Cancellation stops an active child", async () =>
{
    using var cancelled = new CancellationTokenSource(TimeSpan.FromSeconds(1));
    await ExpectAsync<OperationCanceledException>(() => new ProcessRunner(Directory.GetCurrentDirectory())
        .RunAsync("dotnet", [typeof(Program).Assembly.Location, "--wait"], cancelled.Token));
});
await CheckAsync("Oversized process output terminates explicitly", async () =>
{
    await ExpectAsync<InvalidOperationException>(() => new ProcessRunner(Directory.GetCurrentDirectory())
        .RunAsync("dotnet", [typeof(Program).Assembly.Location, "--large-output"], CancellationToken.None));
});
await CheckAsync("Oversized context is rejected", () =>
{
    try
    {
        ReviewContext.ValidateSize(ReviewContext.MaxContextCharacters + 1);
        throw new InvalidOperationException("Oversized context was accepted.");
    }
    catch (ArgumentOutOfRangeException)
    {
        return Task.CompletedTask;
    }
});
await CheckAsync("Out-of-root context is rejected", async () =>
{
    await ExpectAsync<ArgumentException>(() => Task.Run(() =>
        ReviewContext.RejectLinkedPath(Directory.GetCurrentDirectory(),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "outside.cs"))));
});
await CheckAsync("Invalid run ID never reaches GitHub", async () =>
{
    await ExpectAsync<ArgumentException>(() => new GitHubPipeline(new ProcessRunner(Directory.GetCurrentDirectory()))
        .StatusAsync("-1", new string('a', 40), CancellationToken.None));
});
await CheckAsync("Invalid expected SHA never reaches GitHub", async () =>
{
    await ExpectAsync<ArgumentException>(() => new GitHubPipeline(new ProcessRunner(Directory.GetCurrentDirectory()))
        .StatusAsync("1", "not-a-sha", CancellationToken.None));
});
await CheckAsync("Invalid review PR never reaches GitHub", async () =>
{
    await ExpectAsync<ArgumentException>(() => new GitHubPipeline(new ProcessRunner(Directory.GetCurrentDirectory()))
        .ReviewAsync("main", "../1", CancellationToken.None));
});
await CheckAsync("Missing model fails before AI access", async () =>
{
    var original = Environment.GetEnvironmentVariable("MYLEARNINGAGENT_MODEL");
    try
    {
        Environment.SetEnvironmentVariable("MYLEARNINGAGENT_MODEL", null);
        await ExpectAsync<InvalidOperationException>(() => new CopilotAgent()
            .RunAsync("review", "example", CancellationToken.None));
    }
    finally
    {
        Environment.SetEnvironmentVariable("MYLEARNINGAGENT_MODEL", original);
    }
});
await CheckAsync("Oversized task fails before AI access", async () =>
{
    await ExpectAsync<ArgumentOutOfRangeException>(() => new CopilotAgent()
        .RunAsync(new string('x', ReviewContext.MaxContextCharacters + 1), "source", CancellationToken.None));
});
Console.WriteLine($"{totalChecks - failures.Count}/{totalChecks} regression checks passed.");
foreach (var failure in failures)
{
    Console.Error.WriteLine(failure);
}
return failures.Count == 0 ? 0 : 1;

async Task CheckAsync(string name, Func<Task> test)
{
    totalChecks++;
    try
    {
        await test();
        Console.WriteLine($"PASS: {name}");
    }
    catch (Exception exception)
    {
        failures.Add($"FAIL: {name}: {exception.Message}");
    }
}

static async Task ExpectAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
