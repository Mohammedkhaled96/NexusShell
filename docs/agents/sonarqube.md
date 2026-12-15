# SonarQube quality analysis

NexusShell uses SonarQube's model of quality in three places, so the words mean the
same everywhere:

| Where | When | What it does |
|---|---|---|
| [`docs/agents/quality.md`](quality.md) | Always | The rules, with Sonar rule ids, severities and the quality gate |
| [`.claude/agents/quality-reviewer.md`](../../.claude/agents/quality-reviewer.md) | Before a task is reported done (Claude Code) | Read-only subagent: runs `eng/quality-check.ps1`, reviews the diff against the rules, reports a Sonar-style quality gate |
| [`.github/workflows/sonar.yml`](../../.github/workflows/sonar.yml) | Every push to `NexusShell_master` and every PR, once enabled | Real SonarQube Cloud analysis with coverage of `NexusShell.Core`; fails when the quality gate fails |

## Using the quality-reviewer agent (Claude Code)

Ask Claude Code to "run the quality-reviewer on my changes", or it runs it itself
before reporting a task as done (see `CLAUDE.md`). It never edits files. Fix every
Blocker, Critical and Major finding, then run it again. Other agents can follow the
same steps by hand: `eng\quality-check.ps1`, then
[review-checklist.md](review-checklist.md).

## Enabling SonarQube Cloud (maintainer, one time)

1. Sign in at sonarcloud.io with GitHub and **import** the `NexusShell` repository
   (free for public repositories). Note the **organization key** and **project key**.
2. In the SonarQube Cloud project: **Administration → Analysis Method → turn off
   Automatic Analysis** (CI-based analysis is used so coverage and the C# build are included).
3. In SonarQube Cloud: **My Account → Security → generate a token**.
4. In GitHub: **Settings → Secrets and variables → Actions**:
   - Secret `SONAR_TOKEN` = the token;
   - Variable `SONAR_ORGANIZATION` = the organization key;
   - Variable `SONAR_PROJECT_KEY` = the project key.
5. Run the **Sonar** workflow (Actions → Sonar → Run workflow). Until all three values
   exist the job skips with a notice and stays green.
6. Recommended project settings: quality gate "Sonar way" (new code: 0 new issues,
   hotspots reviewed, coverage ≥ 80 %, duplication ≤ 3 %); new code definition
   "previous version" or "number of days: 30".

## How the workflow works

`begin` (scanner injects the Sonar C# analyzers into the build) → `dotnet build`
(`--no-incremental`, so every file is analysed) → `dotnet-coverage collect "dotnet test"`
(writes `coverage.xml`) → `end` (uploads and waits for the quality gate). During the
analysis build the scanner reports analyzer findings to Sonar instead of failing the
compile; the normal CI workflow still enforces 0 warnings.

Exclusions: `WebTerminal/xterm.js` (third-party), `bin/`, `obj/`. Coverage is measured
on `NexusShell.Core` only — the WPF app is checked by hand ([testing.md](testing.md)).
The Core sources are compiled by two projects (Core itself, and the app as linked
files); if the scanner warns that a file belongs to more than one project, that is
expected — check that Core's issues still appear once.

## Why there is no SonarLint/SonarAnalyzer package in the projects

Adding `SonarAnalyzer.CSharp` as a `PackageReference` would change
`NexusShell.App/packages.lock.json` and add a dependency to every build, which the
golden rules forbid. The analysis runs in CI instead. Developers who want findings in
the editor can install the **SonarQube for IDE** extension (Visual Studio, VS Code,
Rider) and bind it to the SonarQube Cloud project — nothing in the repository changes.

## Triaging findings

- **Bug / Vulnerability:** fix in the same PR when it is in new code; otherwise open an
  issue.
- **Security hotspot:** review it in SonarQube Cloud: fix it, or mark it "Safe" with a
  sentence explaining why (and put the same sentence in a code comment).
- **Code smell in old code:** fix when you work in that method anyway (Clean as You Code).
- **False positive:** mark it in SonarQube Cloud with the reason. Don't add
  `#pragma warning disable` or `// NOSONAR` without a comment explaining why.
