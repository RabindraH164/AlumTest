using System.Text;

namespace MyLearningAgent;

public static class ReviewContext
{
    public const int MaxContextCharacters = 100_000;
    private static readonly string[] SourcePaths =
    [
        "AGENTS.md",
        ".github/copilot-instructions.md",
        "Code/TestProject/TestProject.csproj",
        "Code/TestProject/WebWorkerClient.cs",
        "Code/TestProject/WorkerMethods.cs",
        "Code/TestProject/wwwroot/dotnet-web-worker-client.js",
        "Code/TestProject/wwwroot/dotnet-web-worker.js"
    ];

    public static string ReadSource(string root)
    {
        var content = new StringBuilder();
        foreach (var relativePath in SourcePaths)
        {
            var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            RejectLinkedPath(root, path);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Required context file is missing.", relativePath);
            }
            var info = new FileInfo(path);
            if (info.Length > MaxContextCharacters)
            {
                throw new InvalidOperationException($"Context file exceeds the limit: {relativePath}");
            }
            content.AppendLine($"--- {relativePath} ---");
            content.AppendLine(File.ReadAllText(path));
            ValidateSize(content.Length);
        }
        return content.ToString();
    }

    public static void ValidateSize(int length)
    {
        if (length < 0 || length > MaxContextCharacters)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Context exceeds the configured limit.");
        }
    }

    public static void RejectLinkedPath(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root);
        var current = Path.GetFullPath(path);
        var relative = Path.GetRelativePath(fullRoot, current);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar) || Path.IsPathRooted(relative))
        {
            throw new ArgumentException("Context path must be inside the workspace.", nameof(path));
        }
        while (true)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Symbolic links and junctions are not permitted in source context.");
            }
            var parent = Path.GetDirectoryName(current);
            if (parent is null)
            {
                break;
            }
            current = parent;
        }
    }
}
