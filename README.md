# MyLearningAgent / AlumTest

An independent C# build-planning and read-only review agent, using Copilot SDK
2.0.16, with GitHub Actions for deterministic builds.
The existing `Code\TestProject` .NET 11 Razor/browser worker library is preserved.

## Start locally

Install .NET SDK 11.0.100, Git and GitHub CLI. Run from this repository root:

```powershell
dotnet restore MyLearningAgent.slnx --locked-mode
dotnet build MyLearningAgent.slnx --configuration Release --no-restore
dotnet run --project Code\MyLearningAgent.Tests --configuration Release --no-build
dotnet run --project Code\MyLearningAgent -- --help
dotnet run --project Code\MyLearningAgent -- build --approve-execution
```

The regression project is a dependency-free executable with real assertions
and a failing exit code. It is not a `dotnet test` project.
TestProject has no automated browser/runtime tests or runnable host yet.

## Agent use

For interactive implementation in VS Code, open this repository and select
`build-agent`. Select `code-review-agent` for a separate read/search-only review.
The SDK CLI intentionally proposes changes rather than autonomously applying
them: it cannot execute model-requested tools. Apply approved changes with the
VS Code build agent, then use deterministic validation.

AI commands require your approved Copilot authentication, entitlement and a
model available to that account. `gh` write access does not imply AI access.
SDK runtime authentication is separate from VS Code sign-in; authenticate with
a compatible Copilot CLI/runtime or approved protected SDK environment.
Never place tokens in the repository or command arguments.

```powershell
$env:MYLEARNINGAGENT_MODEL = "<available-model-id>"
dotnet run --project Code\MyLearningAgent -- plan "Improve worker request lifecycle" --approve-ai
git add Code
dotnet run --project Code\MyLearningAgent -- review origin/main --approve-ai
```

Review uses bounded target source plus tracked changes against the selected
base (including staged changes, not untracked files). Oversized input fails
explicitly rather than silently omitting evidence. Source includes the fixed
TestProject context; other changed files may need additional context supplied
through the interactive reviewer. AI output is advisory, not a merge decision.

## GitHub builds

Destination: [RabindraH164/AlumTest](https://github.com/RabindraH164/AlumTest).
`build.yml` runs on main pushes, PRs and explicit dispatch. It installs the
pinned SDK, restores lock files, builds all projects, executes regression checks
and checks formatting. No AI secrets are needed in build jobs.
After a successful build, `native-copilot-review` automatically discovers the
open PR whose head matches the built revision and requests native review.
For PR events it uses the PR number and validates the current head SHA.
If no open PR matches (for example, a main build after merging), it reports
native PR review as not applicable. Ambiguous matches fail explicitly.
The repository-local NuGet.Config uses only nuget.org, avoiding inherited
machine-specific private feeds. Restore lock files are committed for CI.
Until the implementation PR is merged, select `feature/build-review-agent`
when running the workflow from GitHub. `main` still contains the original
baseline workflow, not this automatic post-build review integration.

```powershell
gh auth login --hostname github.com --git-protocol https --web
dotnet run --project Code\MyLearningAgent -- pipeline run main --approve-remote
dotnet run --project Code\MyLearningAgent -- pipeline status <run-id> <expected-sha>
```

The build also executes `Code\MyLearningAgent.Tests\Workflow.Tests.ps1`,
which runs the actual inline review scripts against mocked GitHub responses.

Dispatch requests an exact run ID from GitHub. If unavailable, the agent reports
uncertainty and requires inspecting GitHub before retrying. Status verifies the
head SHA; queued/in-progress/failed states remain explicit.

## Native GitHub Copilot review

Native Copilot PR review can be requested by the automatic repository ruleset
or the automatic post-build `native-copilot-review` job in `build.yml`. The job calls GitHub's
native review API; it does not run our SDK reviewer or execute PR source.
It requires `COPILOT_REVIEW_TOKEN` in repository Actions secrets from an approved
account with repository access, applicable API permissions and native Copilot
code-review entitlement. Do not paste tokens into chat or source.
The job fails explicitly if the secret is missing or GitHub rejects eligibility.
It never falls back to a different account or treats missing review as success.
An already-pending review (HTTP 409) is reported without creating a duplicate.

The initial request as RabindraH164 returned HTTP 422 `ACTOR_INELIGIBLE`.
Automatic review rules were created successfully, but this does not prove a
review ran. Resolve license/organization policy before expecting native review.

```powershell
dotnet run --project Code\MyLearningAgent -- pipeline review feature/build-review-agent 1 --approve-remote
```

A review request accepted by GitHub is still pending evidence: inspect the PR
for a completed review tied to its current commit. Enable review of new
pushes to avoid stale evidence. Settings and availability must be verified on
GitHub; see [GitHub guidance](https://docs.github.com/en/copilot/how-tos/copilot-on-github/set-up-copilot/configure-code-review).

The SDK `review` command and `code-review-agent` are our reviewers, not native
GitHub Copilot PR review. An in-pipeline SDK inference reviewer is not enabled.
Both `pipeline run` and `pipeline review` now build first and trigger native
review afterwards. `pipeline review` only supplies an optional explicit PR
override; the PR head must match the built revision. Build jobs never receive
the review token. The review job does not check out or execute PR source.
Fork PRs do not receive repository secrets, so an eligible credential cannot
be assumed for those events. Only trusted collaborators should be allowed to
modify workflows that use the protected review credential.

## Safety and architecture

- Explicit approval flags for code execution, AI transmission and remote builds.
- No model tools; all SDK permission requests denied; fresh sessions per command.
- The pinned SDK marks permission denial and extension opt-out experimental;
  narrowly scoped, documented compiler suppressions preserve those safeguards.
- No shell interpolation, automatic push/merge or unrestricted repair loops.
- Process timeouts, cancellation, output bounds and source-context size limits.
- No credentials in source. Build and review evidence are separate.
- The local machine and SDK are not a sandbox; builds execute project code.

See [contributor guidance](AGENTS.md) and the
[architecture draft](ARCHITECTURE-DRAFT.md) for design and planned extensions.
