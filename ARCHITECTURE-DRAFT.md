# MyLearningAgent: build and code-review agent

Status: APPROVED INITIAL DESIGN; implementation started for
RabindraH164/AlumTest. The starting-point observations below describe the
initial inspection, not current deployment status. See README.md and GitHub
Actions/PR evidence for implementation and validation status.

Initial implementation uses SDK 2.0.16 planning/review sessions with no tools
and permission denial. The interactive VS Code build agent handles approved
edits. Deterministic CLI commands perform local builds and remote dispatch.
This deliberately narrows the proposed SDK build-role tool boundary in v1:
model-generated plans cannot directly execute or modify the workspace.

GitHub's native Copilot review REST API is integrated into an automatic
post-build review-request job. After a successful build, it selects the open PR
matching the built revision (or validates an explicit PR override). It reports
no matching PR as not applicable and rejects ambiguous or stale PRs.
That job does not check out or execute PR code, uses a separately protected
eligible-user credential, and reports
request acceptance separately from completed review. An initial request with
RabindraH164 was denied with ACTOR_INELIGIBLE; the automatic rule alone does
not overcome account entitlement or organization policy.

## 1. Goal and inspected starting point

Create a local agent that helps develop a project, builds it, reviews its
changes, prepares GitHub Actions pipelines, triggers remote builds, and brings
build and review evidence back to the developer.

Project root: `C:\DEV\_Agents\MyLearningAgent`.

The existing [TestProject](Code/TestProject/TestProject.csproj) is the first
target, not something to replace:

- [Solution](Code/TestProject/TestProject.slnx): one project.
- Target: `net11.0`, Razor SDK, WebAssembly package `11.0.0`.
- [WebWorkerClient](Code/TestProject/WebWorkerClient.cs): C# JS interop wrapper.
- [WorkerMethods](Code/TestProject/WorkerMethods.cs): browser-exported greeting.
- [JavaScript client](Code/TestProject/wwwroot/dotnet-web-worker-client.js)
  and [worker](Code/TestProject/wwwroot/dotnet-web-worker.js): worker messaging
  and .NET runtime initialization.
- It is a library, not an automated test project or standalone Blazor host.
  Browser execution needs a host application; a build alone cannot prove it works.
- Local SDKs include `11.0.100`. No build or test was run during drafting.
- The root is not currently a Git repository. No GitHub destination is known.

Existing `.vs`, `bin`, and `obj` directories must be excluded from Git.

## 2. Recommended architecture

Use a separate C# console application with the Copilot SDK. Keep the first
version local and CLI-based: no Azure hosting, database, web UI, or dependency
on the Jeeves repository is required.

The following components and connections are proposed, not implemented.

```mermaid
flowchart TB
    User["Developer in VS Code or terminal"]
    Host["MyLearningAgent CLI - orchestration and approvals"]
    SDK["Copilot SDK - reasoning and tool selection"]
    Policy["Tool policy - approved root, commands and permissions"]
    Builder["Build role - implement approved changes"]
    Reviewer["Review role - read-only independent session"]
    Local["Local tools - files, git, dotnet"]
    GitHub["GitHub adapter - gh CLI and API"]
    Repo["GitHub repository and pull request"]
    CI["GitHub Actions - restore, build and tests"]
    CCR["Native GitHub Copilot PR review"]
    Evidence["Run evidence - commit SHA, logs and findings"]

    User --> Host
    Host <--> SDK
    SDK --> Builder
    SDK --> Reviewer
    Builder --> Policy
    Reviewer --> Policy
    Policy --> Local
    Host --> GitHub
    GitHub --> Repo
    Repo --> CI
    Repo -->|"Configured automatic review rule"| CCR
    CI -->|"Successful build: request review for matching open PR"| CCR
    CI --> Evidence
    CCR --> Evidence
    GitHub -->|"Collect workflow and PR results"| Evidence
    Evidence --> Host
    Host --> User
```

### Ownership and responsibilities

| Component | Responsibility | Boundary |
| --- | --- | --- |
| CLI orchestrator | Execute plan, build, review and remote-run commands; track state | Owns approval decisions and run evidence |
| Copilot SDK | Reason about requirements and use explicitly permitted tools | Cannot bypass host tool policy |
| Build role | Propose and implement approved changes; use deterministic build tools | No automatic push, merge or repository administration |
| Review role | Inspect diff, nearby source and standards; produce evidenced findings | Separate read-only session; no source edits or build execution |
| Local tool adapter | Confined file operations and allow-listed process calls | Argument arrays, timeouts, cancellation and output limits |
| GitHub adapter | Create approved PRs, dispatch builds and retrieve evidence | Explicit repository identity; least-privilege authentication |
| Actions pipeline | Execute reproducible build/test commands | Isolated hosted runner; no AI credential in ordinary build jobs |
| Native Copilot review | GitHub-managed review of PR changes | Separate service, policy and entitlement from SDK sessions |

Two roles are sufficient initially. Do not create many specialist agents until
the first complete build/review loop works.

## 3. End-to-end workflow

```mermaid
sequenceDiagram
    actor Developer
    participant Agent as MyLearningAgent
    participant Local as Local workspace
    participant GH as GitHub
    participant CI as GitHub Actions
    participant Copilot as Native Copilot review

    Developer->>Agent: Describe change
    Agent->>Local: Inspect target and prepare plan
    Agent-->>Developer: Plan and approval request
    Developer->>Agent: Approve local implementation
    Agent->>Local: Edit, restore, build and run applicable tests
    Agent->>Local: Read-only review of resulting diff
    Agent-->>Developer: Changes, findings and build evidence
    Developer->>Agent: Approve push and PR creation
    Agent->>GH: Push branch and open PR
    GH->>CI: PR event or explicit workflow dispatch
    GH->>Copilot: Automatic PR review when configured
    CI-->>GH: Build status, logs and artifacts
    Copilot-->>GH: PR review and comments
    Agent->>GH: Retrieve results for the exact commit
    Agent-->>Developer: Build and review results; proposed corrections
```

Fixes require approval and produce a new commit followed by new validation.
Use bounded attempts, not an unlimited self-repair loop. Never auto-merge in v1.

Run state: planned -> approved -> local validation -> local review -> approved
publication -> remote validation -> evidence collected. Failure, cancellation,
missing review, and unavailable authentication remain explicit outcomes.

## 4. GitHub pipeline and Copilot review

### Build pipeline

Proposed workflow: `.github/workflows/build.yml`.

- Triggers: `pull_request`, pushes to the chosen default branch, and
  `workflow_dispatch` for agent-triggered online builds.
- Start with a Windows hosted runner and a pinned compatible .NET 11 SDK.
  Verify runner/SDK availability before writing the final workflow.
- Restore and Release-build `Code\TestProject\TestProject.slnx`.
- Add test execution only after real test projects exist. Report the initial
  test state as "not configured", not "tests passed".
- Upload useful logs and, once present, test results; propagate nonzero exits.
- Apply a timeout, concurrency cancellation, SHA-pinned third-party Actions,
  and job-scoped least-privilege permissions.
- Trigger manually through `gh workflow run`, then follow the specific run ID
  and verify that its head SHA matches the requested revision.
- Manual dispatch requires the workflow to exist on the default branch.
  Account for GitHub's event-suppression rules for `GITHUB_TOKEN` automation;
  do not assume a bot-created PR will trigger every workflow.

### Native GitHub Copilot code review

Native Copilot PR review is not the same as running an SDK reviewer inside a
workflow. Recommended v1 integration:

1. Create a PR for the approved branch.
2. Configure the repository ruleset to automatically request Copilot review,
   including review of new pushes if available and desired.
3. Keep build CI and native review as parallel GitHub checks/activities.
4. Collect native review comments and local agent findings as separate evidence,
   with author, source and commit association preserved.

Do not assume a normal `GITHUB_TOKEN` authenticates Copilot SDK inference or
is eligible to request native review. Use the documented native review REST
endpoint with an approved eligible credential for the post-build job. Validate
organization policy, plan, review availability and permissions first.

If "review from the pipeline" specifically means an AI reviewer executing
inside Actions, add an optional `agent-review.yml` in a later phase. It runs
our SDK review role, NOT the native GitHub Copilot PR reviewer. It needs
separately approved noninteractive authentication and spending limits.
Do not expose that credential to untrusted fork PRs. Review source as data,
disable execution tools, and separate privileged publishing from analysis.

Native AI review is advisory in the initial design. Require successful build
checks and human approval for merging. Missing or stale AI review must be shown
as unavailable/incomplete, not clean. Any later AI merge gate needs an explicit,
tested policy for current-commit review evidence.

## 5. Proposed layout

```text
MyLearningAgent\
  ARCHITECTURE-DRAFT.md             this approval draft
  Code\
    TestProject\                   existing target, preserved
    MyLearningAgent\               new C# CLI and orchestration
      Agents\                      build/review role definitions
      Tools\                       local and GitHub adapters
      Models\                      findings and run-state contracts
    MyLearningAgent.Tests\         agent regression tests
    TestProject.Tests\             focused target tests where feasible
  .github\
    copilot-instructions.md        shared project review guidance
    workflows\
      build.yml                    deterministic CI
      agent-review.yml             optional later SDK-based review
  .gitignore
  global.json                      approved reproducible SDK selection
```

Keep these as folders/modules inside one CLI project initially, not many
services or assemblies. A browser host and smoke tests can follow separately
if runtime validation of TestProject is approved.

Suggested commands: `plan`, `build`, `review`, `pipeline prepare`,
`github publish`, `github build`, and `github results`. Exact CLI syntax is
an implementation decision.

## 6. Safety and evidence

- Limit writes to the configured target workspace; resolve canonical paths.
- Treat source, diffs, comments and build logs as untrusted prompt content.
- The shared local machine is not a sandbox. Compilation can execute MSBuild
  targets: require permission before running project code or build commands.
- Enforce tool permissions in code, not only in agent prompts.
- Separate read-only review permissions from implementation permissions.
- Require explicit approval before pushing, creating remote resources,
  changing repository rules, triggering paid work, or modifying workflows.
- Use protected authentication; never write credentials into source or logs.
- Send repository content to AI only under the organization's approved
  provider and data-handling policy. Avoid uploading to unrelated services.
- Bound diff/log sizes, tool execution times, retries and review spending.
- Record run ID, target repository, base/head SHAs, command exits, artifacts,
  review source, findings and missing evidence. Exclude sensitive content.
- Propagate cancellation and release processes, sessions and subscriptions.
- Do not present a draft pipeline as verified until an actual remote run passes.

## 7. Implementation phases and acceptance

1. **Bootstrap:** approve stack/repository; create the independent CLI project,
   ignore generated files, establish standards and SDK pinning.
2. **Local loop:** build the existing target, review a deliberate change, and
   verify denied paths/commands, failures, timeout and cancellation handling.
3. **GitHub CI:** publish only with approval, create the workflow, trigger a
   real online build, retrieve its exact run and confirm the expected SHA.
4. **Native review:** configure permitted automatic review, obtain an actual
   Copilot PR review, and display its findings separately from agent findings.
5. **Optional extension:** add an authenticated in-pipeline SDK review and a
   browser smoke-test host only if requested.

Completion means a real change in the existing TestProject can pass through
the approved local build/review and remote build/native-review loop with
traceable evidence. No test/review availability is inferred from a green build.

## 8. Decisions needed before implementation

- Approve the recommended C# CLI plus Copilot SDK, or choose another stack/UI.
- Supply the GitHub owner/repository; choose existing versus new and visibility.
- Confirm that .NET 11 remains the target; preserve it unless a change is approved.
- Choose native Copilot PR review only, or also SDK review inside Actions.
- Confirm organization permissions, approved AI authentication and spending.
- Approve the publishing/remote-build policy and whether browser smoke testing
  belongs in the first version.

## References checked during drafting

- [Copilot SDK and supported language/runtime architecture](https://github.com/microsoft/copilot-sdk).
  Package names and runtime behavior are transitioning; verify the selected
  release during implementation rather than copying older SDK assumptions.
- [GitHub: configuring automatic Copilot code review](https://docs.github.com/en/copilot/how-tos/copilot-on-github/set-up-copilot/configure-code-review).
  Ruleset and organization capabilities must be checked for the destination.
- [GitHub: native Copilot review REST API](https://docs.github.com/en/rest/pulls/copilot-code-review).
