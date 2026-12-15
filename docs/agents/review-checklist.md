# Review checklist and Definition of Done

Use this list on your own diff before you report a task as done, and when you review
someone else's. Claude Code users can run the `quality-reviewer` subagent, which works
through the same list and reports in the format below.

## Definition of Done

- [ ] The task is done as asked; extra changes are listed in the report.
- [ ] `dotnet build NexusShell.sln -c Release` → **0 warnings, 0 errors**.
- [ ] `dotnet test NexusShell.sln -c Release` → all pass; new Core logic has tests.
- [ ] `eng\quality-check.ps1` passes.
- [ ] No new runtime packages; `NexusShell.App/packages.lock.json` unchanged.
- [ ] `requireAdministrator` still in `app.manifest`; version unchanged (unless a release).
- [ ] UI changes checked in the running app (keyboard + screen-reader names); what was
      not checked is said in the report.
- [ ] Feature file updated; Help text and README updated for user-visible changes;
      AGENTS.md catalog updated for a new feature.
- [ ] Nothing committed or pushed unless the maintainer asked.

## Review questions

**Reliability**
- Can anything here throw on the UI thread, or block it?
- Are processes, timers, tokens and streams disposed or cancelled on every path?
- What happens with a missing, old or corrupt data file? With no network? With no API key?

**Security**
- Does any user, file or network data reach a command line, path, URL or registry key?
  Is it validated or quoted?
- Are new secrets encrypted at rest and kept out of logs?
- Are programs started by full path, in a known working folder?
- Are all URLs `https://`, and is TLS validation untouched?

**Maintainability**
- Is each method short and readable (cognitive complexity ≤ 15)?
- Is there duplicated logic or a repeated literal that should be shared?
- Is logic that needs no UI in `NexusShell.Core` with tests?
- Do names, comments and docs match what the code does now?

**Accessibility**
- Does every new control have an accessible name, keyboard access and visible focus?
- Is each status change announced once (not per line, not per keystroke)?
- Is any meaning carried only by colour or sound?

**Compatibility**
- Do saved settings, flows and API Tester files from the previous version still load?
- Do existing keyboard shortcuts still bind (no renamed command properties)?

## Report format (Sonar style)

```
Quality Gate: PASSED | FAILED

Build: 0 warnings, 0 errors        Tests: 170 passed, 0 failed
Repository checks: lock file ✓  manifest ✓  version ✓  Core links ✓  docs links ✓

Bugs (Reliability)         n   — highest severity: …
Vulnerabilities (Security) n
Security Hotspots          n   — reviewed: n
Code Smells                n
Coverage (new Core code)   …   Duplications: …

Findings (most severe first)
1. [Critical][Bug] NexusShell.App/Services/X.cs:123 — what is wrong.
   Why it matters: … (rule S4462)
   Fix: …
2. …

Not verified: … (for example: GUI behaviour, real installs)
```

The gate fails if there is any Blocker or Critical finding, any failed check, or any
unreviewed hotspot in new code.
