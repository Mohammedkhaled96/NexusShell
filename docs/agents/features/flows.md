# Flows — install, update and maintain tools

**Menu:** Managers → Flows (install and maintain tools). A flow is a named list of
steps that installs, updates, removes or checks a developer tool, or runs a maintenance
task. Flows run as background processes with exit-code checks, so "is it installed?",
"skip if already done" and "only if installed with npm" are reliable — unlike typing
into the interactive terminal.

## Files

| File | Role |
|---|---|
| `NexusShell.Core/Flow.cs` | Model: `Flow`, `FlowStep`, `FlowPrerequisite`, `FlowKind`, `ShellKind`, `ToolProbe`, `FlowJson.Options` |
| `NexusShell.Core/FlowCatalog.cs` | **Every built-in flow.** Categories, tool definitions, helper builders, `Merge` |
| `NexusShell.Core/FlowCommands.cs` | Pure helpers: pick the interpreter, PowerShell wrapper, version extraction, output cleaning, CLIXML errors, exit-code meanings, command preview |
| `NexusShell.App/Services/FlowLibrary.cs` | Loads `flows.json`, merges it with the catalog, saves user flows only |
| `NexusShell.App/Services/FlowRunner.cs` | Runs flows and detection probes as processes (timeouts, cancel, output streaming) |
| `NexusShell.App/ViewModels/FlowsManagerViewModel.cs` | Tools list, status checks, running, log, import/export, "Type in terminal" |
| `NexusShell.App/Views/FlowsManagerWindow.xaml(.cs)` | The window and its keyboard handling |
| `NexusShell.Tests/FlowCatalogTests.cs`, `FlowCommandsTests.cs` | Catalog invariants and helper tests |

## The model in one minute

```csharp
Flow            Id ("git.install"), Name, Description, Tool ("Git"), ToolDescription, Category,
                Kind (Install | Update | Uninstall | Status | Task), DetectCommand, Website,
                ConfirmMessage, AfterRunMessage, RunInTerminal, IsRecommended,
                Prerequisites, Steps, IsBuiltIn
FlowStep        Title, DetectCommand (skip if it exits 0), RunIfCommand (run only if it exits 0),
                Command (valid in cmd AND PowerShell) | PowerShellCommand | CmdCommand,
                SuccessExitCodes, TimeoutMinutes (default 15), RequiresAdmin, ContinueOnError, Note
FlowPrerequisite ToolName, DetectCommand, InstallFlowId (offered when missing, e.g. "node.install")
```

Flows that share a `Tool` are shown together as one tool with several actions; the
tool's `DetectCommand` drives the "Installed · 1.2.3" status.

## How a flow runs (`FlowRunner.RunAsync`)

1. Each prerequisite is detected; if missing, the user is asked and its install flow
   runs first (up to 3 levels deep).
2. For each step: `RunIfCommand` must exit 0 (else "Does not apply… skipped") →
   `DetectCommand` exit 0 means "Already done, skipped" → the command is resolved for the
   user's shell (`FlowCommands.Resolve`) → a warning is logged if the step needs admin
   rights and the app isn't elevated → the process runs with the step timeout.
3. Exit 0 or a code in `SuccessExitCodes` is success (with a meaning from
   `DescribeExitCode`, e.g. "Already up to date."); anything else fails the flow unless
   `ContinueOnError`.
4. Output is cleaned (`CleanOutputLine`): colours and spinners removed, progress bars
   become the live "activity" text, PowerShell's CLIXML errors and warnings are decoded.
5. Afterwards the app's PATH is rebuilt from the registry (new tabs see new tools) and
   the tool's status is checked again.

Interpreters: a shell-neutral `Command` runs through `cmd.exe /d /s /c` (fast);
`PowerShellCommand` runs through `powershell.exe -NoProfile -NonInteractive
-ExecutionPolicy Bypass -EncodedCommand` with a wrapper that hides progress, uses UTF-8
and passes native exit codes through. Both start from System32 and run in the user's
profile folder.

## Built-in flows vs. user flows

- Built-in flows are **rebuilt from `FlowCatalog.Create()` at every start** and never
  saved. Changing the catalog is the only way to change them.
- `flows.json` holds only the user's own flows (imported or hand-written). On load,
  `FlowCatalog.Merge` drops entries marked built-in, entries whose `Id` equals a built-in
  `Id`, duplicates and entries without an `Id`; the file is then rewritten without them.
- User flows appear under **My flows** with a "Yours" badge and can be deleted.

## How to: add a tool installed with winget

1. **Find and verify the package id** (read-only):
   `winget show --id <Publisher.Package> -e --source winget`. Never run `winget install`
   on the development machine to test it.
2. **Pick the category** constant: `AiCategory`, `RuntimesCategory`, `DevToolsCategory`,
   `CloudCategory`, `UtilitiesCategory` or `SystemCategory`.
3. **Add it** in the matching `Add…` method of `FlowCatalog.cs`:

```csharp
AddWingetTool(flows,
    new ToolInfo("lazygit", "lazygit", UtilitiesCategory,
        "A simple terminal UI for Git (command: lazygit).",   // what the tool is
        "lazygit --version",                                   // detect: exit 0 only when installed
        "https://github.com/jesseduffield/lazygit"),           // https only
    "JesseDuffield.lazygit");
```

   That creates `lazygit.install`, `lazygit.update` and `lazygit.uninstall`. Optional
   arguments: `after:` (message after install; default says to open a new tab),
   `timeoutMinutes:` (large installers, e.g. Docker uses 45), `uninstall: false`.
4. **Other shapes** — use the existing helpers instead of hand-building steps:

| Tool is published… | Helper | Example in the catalog |
|---|---|---|
| on winget only | `AddWingetTool` | jq, Git, Terraform |
| on winget **and** npm (winget recommended) | `AddWingetOrNpmTool` | Codex CLI, Copilot CLI |
| on npm only | `AddNpmTool` (adds the Node.js prerequisite) | Gemini CLI |
| with its own installer script | build the flows by hand like Claude Code / Antigravity | Claude Code |
| interactive command (sign in, wizard) | `TerminalFlow(...)` (runs in the user's tab) | `gh auth login`, `aws configure` |

5. **Add the tool to `ExpectedTools_ArePresent`** in `FlowCatalogTests` if it is one
   users will look for.
6. **Run the tests** — the catalog tests check every rule below automatically.

## How to: add a check or maintenance task

```csharp
var tool = new ToolInfo("system", "System", SystemCategory, "Quick reports about this computer.", null, null);
var flow = NewFlow(tool, "battery", FlowKind.Status, "Show battery health",
    "Shows the battery's design and full-charge capacity. Nothing is changed.");
flow.Steps.Add(new FlowStep
{
    Title = "Read battery information",
    PowerShellCommand = "Get-CimInstance Win32_Battery | ForEach-Object { 'Charge: {0}%' -f $_.EstimatedChargeRemaining }",
});
flows.Add(flow);
```

- `FlowKind.Status` ("Check") is **read-only** — it must not change anything.
  `FlowKind.Task` changes something; give it a `ConfirmMessage` when the effect is
  disruptive (closing apps, flushing caches, stopping WSL).
- Prefer a shell-neutral `Command` when the same text works in cmd and PowerShell; else
  give `PowerShellCommand` and, where reasonable, `CmdCommand`.
- Print short, aligned, human lines (`'{0,-10} {1}' -f …`), not raw objects.

## How to: add an interactive flow

Commands that ask the user questions (`gh auth login`, `ssh-keygen`, `aws configure`)
can't run in the background. Use `TerminalFlow(tool, action, name, description, command)`:
it sets `RunInTerminal = true`, and the Run button types the command into the user's tab.
Every step must have a **single-line** command for the shell (tested by
`InteractiveFlows_HaveASingleLineTerminalCommandForPowerShell`).

## Rules (enforced by `FlowCatalogTests` unless noted)

- Ids are `<tool key>.<action>`, unique, case-insensitive (`FlowIds_AreUnique`).
- Every flow has a name, description, tool, category and at least one step; every step
  has a title and runs in both PowerShell and cmd (`EveryStep_HasATitle_AndRunsInBothPowerShellAndCmd`).
- winget commands use `-e --id`, `--source winget` and never prompt
  (`--accept-source-agreements --accept-package-agreements --disable-interactivity`);
  install adds `--no-upgrade` (`WingetCommands_AreExact_UseTheWingetSource_AndNeverPrompt`).
- winget's harmless exit codes count as success: already installed, no newer version,
  nothing to uninstall (`WingetSteps_TreatHarmlessExitCodesAsSuccess`).
- At most one recommended install and exactly one detect command per tool; one tool
  description shared by all its flows.
- Websites are `https://`. Prerequisites point at existing install flows.
- Detect commands exit 0 **only** when the tool is installed and print the version on
  their first line. Prefer `tool --version`; simple commands run through cmd (fast).
  A detect command that succeeds for a "not found" shim is a bug (check the exit code).
- Uninstall flows remove only what the matching install added. **Never delete user
  data, settings or credentials** (for example Claude Code's `.claude` folder stays).
- No uninstall flow for the .NET SDK (NexusShell runs on it).
- PowerShell pitfalls: `[math]::Max(1, $big)` picks the Int32 overload and throws
  (`ScriptCommands_DoNotCallMathMaxWithAnIntLiteral`); check `$LASTEXITCODE` after
  native commands; non-terminating errors don't change the exit code (the runner shows
  them as red lines).
- Keep step text plain and short; the log is read by screen readers.

## Exit codes worth knowing

| Code | Meaning | Constant |
|---|---|---|
| `0x8A150014` | winget: no matching package / not installed | `FlowCommands.WingetNoPackageFound` |
| `0x8A15002B` | winget: no newer version | `FlowCommands.WingetNoApplicableUpgrade` |
| `0x8A150061` | winget: already installed | `FlowCommands.WingetAlreadyInstalled` |
| `9009` | cmd: command not found | `FlowCommands.CmdCommandNotFound` |
| `1` | `npm ls -g <pkg>`: not installed | — |

## User flow file format

Users can import flows (Import… button) or add them to `%AppData%\NexusShell\flows.json`:

```json
[
  {
    "Id": "me.hello",
    "Name": "Say hello",
    "Description": "Prints a greeting.",
    "Tool": "My tools",
    "Category": "My flows",
    "Kind": "Task",
    "Steps": [ { "Title": "Print hello", "Command": "echo hello" } ]
  }
]
```

Enums are written as names (`"Install"`, `"Status"`…). Import skips flows whose `Id`
already exists and flows without steps.

## Verify

1. `dotnet test NexusShell.sln -c Release` — the catalog tests must pass.
2. Run the app → Managers → Flows: the tool appears in the right group, its status is
   right ("Installed · version" or "Not installed"), and **Show commands** shows the
   commands you expect for PowerShell and for a cmd tab.
3. Run only **Check** flows and installs whose detect step will skip (the tool is
   already installed). Don't run real installs, updates or uninstalls on your machine.
