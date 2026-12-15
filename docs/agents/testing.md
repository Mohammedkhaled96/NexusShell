# Testing

## Unit tests (`NexusShell.Tests`)

xUnit tests for `NexusShell.Core`. They run on any OS.

```powershell
dotnet test NexusShell.sln -c Release
```

| Test file | Covers |
|---|---|
| `CommandHistoryBufferTests.cs` | Up / Down history order and keeping the unsent draft |
| `CommandLabelTests.cs` | Command block labels for single- and multi-line commands |
| `FlowCatalogTests.cs` | Every built-in flow: ids, steps, winget rules, detect commands, descriptions, merge with user flows, JSON round-trip |
| `FlowCommandsTests.cs` | Interpreter choice, PowerShell wrapper, version extraction, output cleaning, CLIXML errors, exit-code meanings |
| `GroqModelsTests.cs` | Model lists and "auto" model selection |
| `PromptScanTests.cs` | Prompt detection and stripping |
| `SecretJsonProtectorTests.cs` | Encrypting/decrypting secret fields in API Tester JSON |

**Writing tests**

- Name: `Method_Condition_ExpectedResult` or a sentence (`ToolsHaveOneRecommendedInstall_AtMost_AndOneDetectCommand`).
- One behaviour per test; `[Theory]` + `[InlineData]` for tables of cases.
- Test behaviour through the public API; no reflection into private members.
- No network, no real processes, no writes outside a temp folder, no dependence on
  what is installed on the machine.
- When you fix a bug in Core, add the failing case first.

Coverage (optional, local): `dotnet test NexusShell.sln -c Release --collect "XPlat Code Coverage"`
needs the coverlet collector, which the test project doesn't reference; CI's Sonar job
collects coverage with `dotnet-coverage` instead.

## The quality gate

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File eng\quality-check.ps1
```

Builds (0 warnings), runs the tests, checks the repository rules (lock file, manifest,
version, Core links, docs links) and scans changed lines for common smells. Use
`-SkipBuild` / `-SkipTests` when you only changed docs.

## Manual testing on Windows (the app itself)

The WPF app (ConPTY, WebView2, screen readers) has no automated UI tests. Check UI
changes in the running app and say exactly what you checked.

**1. Protect the developer's machine**

Back up the app data **and** the Explorer context-menu keys. At every start the app
re-points "Open in NexusShell" at the running executable — for a development run
that is `dotnet.exe`, which breaks the menu for the installed app.

```powershell
robocopy "$env:APPDATA\NexusShell" "$env:TEMP\NexusShell-backup" /MIR /XD logs
$ctxKeys = 'Directory\shell\NexusShell', 'Directory\Background\shell\NexusShell'
$i = 0
foreach ($k in $ctxKeys) {
    $i++; $file = "$env:TEMP\NexusShell-ctx$i.reg"
    Remove-Item $file -ErrorAction SilentlyContinue
    reg export "HKCU\Software\Classes\$k" $file /y 2>$null | Out-Null   # no file = key did not exist
}
```

- Never run install, update or uninstall flows, `winget install/upgrade/uninstall`,
  `npm -g` changes, or registry integration toggles to "see if they work".
- In the Flows window, run only **Check** flows, and installs whose detect step will
  skip because the tool is already installed.

**2. Run the app** (close any running copy first — the build can't overwrite it):

```powershell
dotnet build NexusShell.sln -c Release
dotnet NexusShell.App\bin\Release\net10.0-windows10.0.19041.0\NexusShell.App.dll
```

Starting the `.dll` skips the elevation prompt; features that need admin rights say
so. It also rewrites the Explorer context menu (step 1 backed it up). Logs:
`%AppData%\NexusShell\logs\log-YYYYMMDD.txt`.

**3. Check** the "Verify" list in the feature file you changed, plus:
- keyboard only: Tab order, Escape, Enter, shortcuts;
- names and announcements with NVDA, or Accessibility Insights for Windows / Inspect;
- restart the app — saved data is still there and still works.

UI Automation tips: menus are `MenuItem`s that must be expanded before their children
exist (e.g. expand **Managers**, then invoke "Open Flows to install, update and maintain
tools"); list rows expose the names set in their `ItemContainerStyle`.

**4. Restore** (close the app first)

```powershell
robocopy "$env:TEMP\NexusShell-backup" "$env:APPDATA\NexusShell" /MIR /XD logs
$ctxKeys = 'Directory\shell\NexusShell', 'Directory\Background\shell\NexusShell'
$i = 0
foreach ($k in $ctxKeys) {
    $i++; $file = "$env:TEMP\NexusShell-ctx$i.reg"
    reg delete "HKCU\Software\Classes\$k" /f 2>$null | Out-Null
    if (Test-Path $file) { reg import $file 2>$null | Out-Null }
}
```

Robocopy exit codes 0–7 mean success. The registry step puts the context menu back
exactly as it was, including "not there at all".

## What to report

- Build and test results (counts).
- What you checked by hand, on which shell, and what you did **not** check.
- Anything you saw that is out of scope (as a follow-up, not a silent fix).
