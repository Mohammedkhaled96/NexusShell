# AGENTS.md — start here

Instructions for AI coding agents (Claude Code, Codex, Copilot, Cursor, Gemini…) and
for people working on **NexusShell**, an accessible, blind-first Windows terminal: a
.NET 10 WPF app that runs real shells through ConPTY and renders their output as
screen-reader-friendly HTML in WebView2.

This file is the **catalog**. It holds the rules that always apply and points you to
the one instruction file for the part of the app you are changing. Read this file,
then the files the catalog names for your task, **before** you change anything.

> The code is the source of truth. If an instruction file disagrees with the code,
> trust the code, finish the task, and fix the instruction file in the same change.

---

## Golden rules (always)

1. **0 warnings, 0 errors.** `TreatWarningsAsErrors` is on for every project
   (`Directory.Build.props`). Fix warnings; never silence them with `#pragma` or
   `<NoWarn>` without a comment that explains why.
2. **No new runtime dependencies.** Never add a `PackageReference` to
   `NexusShell.App` or `NexusShell.Core`, and never regenerate or hand-edit
   `NexusShell.App/packages.lock.json` (CI restores in locked mode). Test-only
   packages may go in `NexusShell.Tests`.
3. **Keep `requireAdministrator`** in `NexusShell.App/app.manifest`.
4. **Don't change the version** (`<NexusShellVersion>` in `Directory.Build.props`)
   unless the task is a release — see [release-and-ci](docs/agents/features/release-and-ci.md).
5. **Accessibility is a feature, not polish.** Every control has an accessible name,
   everything works from the keyboard, and status changes are announced once. See
   [accessibility-and-sound](docs/agents/features/accessibility-and-sound.md).
6. **Secrets stay secret.** Never log terminal input, API keys, tokens or passwords.
   Secrets at rest are DPAPI-encrypted (`SecretProtector`, `SecretJsonProtector`).
7. **Logic that needs no UI goes in `NexusShell.Core`** (plain `net10.0`, no WPF or
   Windows-only APIs), with unit tests in `NexusShell.Tests`, and is linked into the
   app — see [architecture](docs/agents/architecture.md#nexusshellcore-and-the-link-pattern).
8. **Never claim the GUI works without running it on Windows.** Say exactly what you
   verified and what you did not.
9. **Don't change the developer's machine while testing.** Never run install, update
   or uninstall flows, `winget install/upgrade/uninstall`, or `npm -g` changes to
   "see if it works". Before UI tests, back up `%AppData%\NexusShell` and the Explorer
   context-menu registry keys (the app re-points them at whatever exe runs it), and
   restore both after — the commands are in [testing.md](docs/agents/testing.md).
10. **Don't commit or push** unless the maintainer asks you to. They test first.

---

## Commands

```powershell
dotnet build NexusShell.sln -c Release          # must end with 0 Warning(s), 0 Error(s)
dotnet test  NexusShell.sln -c Release          # xUnit tests for NexusShell.Core
powershell -NoProfile -ExecutionPolicy Bypass -File eng\quality-check.ps1   # full local quality gate
# Run the app without the elevation prompt (development only; back up first, see testing.md):
dotnet NexusShell.App\bin\Release\net10.0-windows10.0.19041.0\NexusShell.App.dll
```

Close the running app before building: the build cannot overwrite a running exe.

---

## Repository map

| Path | What lives there |
|---|---|
| `NexusShell.App/` | The WPF app: `App.xaml.cs` (DI composition root), `Views/`, `ViewModels/`, `Services/`, `Interfaces/`, `Models/`, `WebTerminal/` (WebView2 renderer), `Audios/` |
| `NexusShell.Core/` | Platform-neutral logic compiled into the app as linked sources and unit-tested on its own |
| `NexusShell.Tests/` | xUnit tests for `NexusShell.Core` |
| `docs/agents/` | Instruction files for agents (this catalog points into it) |
| `eng/quality-check.ps1` | Local quality gate (build, tests, repository invariants, smell scan) |
| `packaging/` | Inno Setup installers and winget manifests |
| `.github/workflows/` | CI, CodeQL, Security, Sonar, Release, WinGet |
| `.claude/agents/` | Claude Code subagents, including the `quality-reviewer` |

---

## Task catalog — what to read for your task

| If your task is about… | Read |
|---|---|
| **Adding or changing a Flow** (install, update, uninstall or maintain a tool) | [features/flows.md](docs/agents/features/flows.md) |
| Terminal tabs, shells, ConPTY, output rendering, prompt detection, command input, completion | [features/terminal.md](docs/agents/features/terminal.md) |
| AI assistant (command generation, explain/summarize/clean output, chat, Groq models) | [features/ai-assistant.md](docs/agents/features/ai-assistant.md) |
| API Tester (requests, collections, environments, history) | [features/api-tester.md](docs/agents/features/api-tester.md) |
| A setting, `settings.json`, the Settings window, shell profiles | [features/settings.md](docs/agents/features/settings.md) |
| A keyboard shortcut or a new main-window command / menu item | [features/shortcuts-and-commands.md](docs/agents/features/shortcuts-and-commands.md) |
| Snippets or aliases | [features/snippets-and-aliases.md](docs/agents/features/snippets-and-aliases.md) |
| SSH manager | [features/ssh-manager.md](docs/agents/features/ssh-manager.md) |
| Environment variables manager | [features/environment-variables.md](docs/agents/features/environment-variables.md) |
| Themes, fonts, colours | [features/themes.md](docs/agents/features/themes.md) |
| A **new window or manager** | [features/windows-and-managers.md](docs/agents/features/windows-and-managers.md) |
| Screen readers, live regions, sounds, toast notifications | [features/accessibility-and-sound.md](docs/agents/features/accessibility-and-sound.md) |
| Help text, About, update check, support | [features/help-about-updates.md](docs/agents/features/help-about-updates.md) |
| Version bump, installers, winget, Docker, GitHub workflows | [features/release-and-ci.md](docs/agents/features/release-and-ci.md) |

Always read as well:

| For | Read |
|---|---|
| How the app is put together (layers, DI, threading, storage) | [architecture.md](docs/agents/architecture.md) |
| The coding and quality rules every change must meet | [quality.md](docs/agents/quality.md) |
| How to test and what must be checked by hand | [testing.md](docs/agents/testing.md) |
| The review checklist and Definition of Done | [review-checklist.md](docs/agents/review-checklist.md) |
| Sonar analysis and the quality-reviewer agent | [sonarqube.md](docs/agents/sonarqube.md) |

---

## How to work on a task

1. **Read** this file, the feature file for your task, and [quality.md](docs/agents/quality.md).
2. **Read the code** you will change and its callers. Follow the patterns already there.
3. **Change** the code, following the feature file's how-to and its rules.
4. **Test**: add or update unit tests for any logic in `NexusShell.Core`; run the
   quality gate (`eng\quality-check.ps1`); check UI changes in the running app.
5. **Review** your diff against [review-checklist.md](docs/agents/review-checklist.md).
   Claude Code users can run the `quality-reviewer` subagent for a Sonar-style report.
6. **Document**: update the feature file (and this catalog if you added a feature);
   update `README.md` and the in-app Help (`HelpViewModel`) for user-visible changes.
7. **Report** what changed, what you verified, and what you could not verify.

## Adding a new feature area

Copy [features/_template.md](docs/agents/features/_template.md) to
`docs/agents/features/<feature>.md`, fill it in, and add a row to the task catalog above.
