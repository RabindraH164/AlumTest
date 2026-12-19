# MyLearningAgent contributor guidance

- Preserve the existing TestProject browser library and its public contracts.
- Use C# PascalCase types/members, descriptive camelCase locals, Async suffixes,
  four-space indentation and Allman braces. Keep nullable analysis enabled.
- Keep AI reasoning separate from deterministic process/GitHub operations.
- SDK planning/review sessions have no tools and deny every permission request.
  Do not add unrestricted shell, file access, plugins or MCP servers.
- Require explicit approval for builds, AI transmission and remote dispatch.
- Use process argument arrays, bounded output, timeout and cancellation.
- Surface failures with nonzero exits; missing tests/reviews are not success.
- Never commit credentials, personal logs, build outputs or local IDE state.
- Validate non-trivial changes with focused regression checks and Release builds.
- No automatic push, merge, repository administration or unlimited repair loop.

Validation from the repository root:

```powershell
dotnet build MyLearningAgent.slnx --configuration Release
dotnet run --project Code\MyLearningAgent.Tests --configuration Release --no-build
dotnet format Code\MyLearningAgent\MyLearningAgent.csproj --verify-no-changes --no-restore
```
