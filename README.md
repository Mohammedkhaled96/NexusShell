<div align="center">

# ⚡ NexusShell v4.1.2

### The Modern, Accessible, AI-Powered Windows Terminal

*A smarter way to work with PowerShell, CMD, and WSL — all in one beautiful, accessible interface.*

[![CI](https://github.com/Mohammedkhaled96/NexusShell/actions/workflows/ci.yml/badge.svg)](https://github.com/Mohammedkhaled96/NexusShell/actions/workflows/ci.yml)
[![CodeQL](https://github.com/Mohammedkhaled96/NexusShell/actions/workflows/codeql.yml/badge.svg)](https://github.com/Mohammedkhaled96/NexusShell/actions/workflows/codeql.yml)
[![Security](https://github.com/Mohammedkhaled96/NexusShell/actions/workflows/security.yml/badge.svg)](https://github.com/Mohammedkhaled96/NexusShell/actions/workflows/security.yml)
[![Latest release](https://img.shields.io/github/v/release/Mohammedkhaled96/NexusShell?style=flat-square)](https://github.com/Mohammedkhaled96/NexusShell/releases/latest)

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6?style=flat-square&logo=windows)](https://github.com/Mohammedkhaled96/NexusShell)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Docker Hub](https://img.shields.io/docker/v/mohammedkhaledmahmoud/nexusshell?style=flat-square&logo=docker&logoColor=white&label=Docker%20Hub&color=2496ED)](https://hub.docker.com/r/mohammedkhaledmahmoud/nexusshell)
[![License](https://img.shields.io/badge/License-BSL--1.0-green?style=flat-square)](LICENSE)
[![GitHub Issues](https://img.shields.io/github/issues/Mohammedkhaled96/NexusShell?style=flat-square)](https://github.com/Mohammedkhaled96/NexusShell/issues)

</div>

---

## 🚀 What's New in v4.1.2?

Version 4.1.2 is a quality release: a rebuilt Flows manager, fourteen fixes across the terminal, shortcuts, managers and accessibility, safer flow execution, and a test suite and quality gate behind every change.

---

### 🧰 1. Flows manager, rebuilt
Install, update and uninstall 33 developer tools in 6 categories (Git, Node.js, Python, AI CLIs, cloud CLIs and more), or run quick system checks. Each tool shows whether it is installed and which version. Search, **Show commands**, progress you can follow with **Stop**, a step log that shows PowerShell errors and warnings, **Type in terminal**, and your own flows in `flows.json`.

### 🖥️ 2. Terminal
* **`Shift + Enter` now starts a new line** in the Command Input box at the prompt; `Enter` runs all the lines in order. Up and Down move between the lines, and Down past your newest command brings back what you were typing.
* The output view follows new text only while you are at the bottom, so you can read back without being pulled down.
* Switching shell starts a clean view numbered from Command 1; output that arrives before a command block starts is no longer lost.
* Commands complete even when the shell already had child processes, and text pasted while a program runs reaches that program.
* **Find in Output** (`Ctrl + F`) opens.

### ⌨️ 3. Shortcuts, settings and managers
* `Ctrl + T`, `Ctrl + O`, `Ctrl + L` and `F5` keep working after your own shortcuts load.
* Settings apply as soon as you press **Save**.
* The Alias, Snippet and SSH managers save deletions and ask before closing with unsaved changes.
* New installs get an `ll` alias that works in PowerShell (`Get-ChildItem -Force`). If you are upgrading, your `ll` still runs `ls -la`; change it in the Alias Manager if you use PowerShell.

### ♿ 4. Accessibility and messages
* Lists announce item names instead of internal type names.
* No blocking box before the update check; the API Tester marks a 404 as a failure; Ask AI keeps its dialog open when the request is empty.

### 🔒 5. Security and quality
* API Tester tokens, passwords and secret variables are encrypted at rest with Windows DPAPI.
* Flows start system tools by their full path and run in your profile folder.
* The Groq `auto` model is chosen from the models your key can use.
* 188 unit tests, a local quality gate and SonarQube analysis support; contributor and AI-agent instructions in [`AGENTS.md`](AGENTS.md).

### ✨ Still in 4.1.x
* Authentic terminal streaming to PowerShell, CMD, WSL and interactive CLIs (`agy`, `claude`, `fzf`, Inquirer menus), with the selected menu item announced as you move.
* Dynamic PowerShell autocompletion with positional speech feedback (`"Item, 1 of 12"`).
* Quiet typing for screen readers, and subtle, volume-scaled sound cues that never cut each other off.

---

## 📥 Installation

### Option 1 — Windows Package Manager (Recommended)
```powershell
winget install MF.NexusShell
```

### Option 2 — Manual Installer
1. Download **`NexusShell_Setup.exe`** from the [GitHub Releases Page](https://github.com/Mohammedkhaled96/NexusShell/releases).
2. Run the installer to set up the program, create desktop shortcuts, and optionally add it to your system PATH.
3. For silent installations, download **`NexusShell_Silent_Setup.exe`** which installs the app completely in the background.

### Option 3 — Docker

📦 **[`mohammedkhaledmahmoud/nexusshell`](https://hub.docker.com/r/mohammedkhaledmahmoud/nexusshell)** on Docker Hub

> **NexusShell does not run inside the container.** It is a WPF desktop app — it
> drives Win32 ConPTY, hosts Chromium through WebView2, encrypts your key with
> DPAPI and speaks to NVDA and JAWS. A container has none of that. The image
> **carries** the published `win-x64` build with a SHA-256 for every file, so a
> release can be pulled, pinned by digest and verified from any machine. For
> everyday use, Option 1 is simpler.
>
> This is for CI runners, scripted installs, offline mirrors and anyone who
> would rather pin a digest than download a zip.

**Get the build onto this machine** — it lands in `.\out`, then run it normally:

```powershell
docker run --rm -v "${PWD}\out:/out" mohammedkhaledmahmoud/nexusshell:latest
.\out\NexusShell.App.exe
```

```bat
REM cmd.exe
docker run --rm -v "%CD%\out:/out" mohammedkhaledmahmoud/nexusshell:latest
```

```bash
# Linux/macOS — to stage or mirror a release; the binaries need Windows to run
docker run --rm -v "$PWD/out:/out" mohammedkhaledmahmoud/nexusshell:latest
```

**Other commands:**

```powershell
docker run --rm mohammedkhaledmahmoud/nexusshell:latest verify   # re-hash every shipped file
docker run --rm mohammedkhaledmahmoud/nexusshell:latest list     # print SHA256SUMS
docker run --rm mohammedkhaledmahmoud/nexusshell:latest version  # print the version
docker run --rm mohammedkhaledmahmoud/nexusshell:latest help     # usage
```

**Tags:** `latest`, or a release such as `4.1.2`. For anything you intend to keep,
pin the digest instead — a tag can be moved, a digest cannot:

```powershell
docker pull mohammedkhaledmahmoud/nexusshell@sha256:<digest>
```

Check what you extracted at any time, against the `SHA256SUMS` that came with it:

```powershell
Get-Content .\out\SHA256SUMS | ForEach-Object {
    $expected, $relative = $_ -split '\s+', 2
    $actual = (Get-FileHash ".\out\$($relative.TrimStart('./'))" -Algorithm SHA256).Hash.ToLower()
    if ($actual -ne $expected) { "MISMATCH: $relative" }
}
```

Running NexusShell still needs **Windows 10 1903+ (x64)** and the
[WebView2 runtime](https://developer.microsoft.com/microsoft-edge/webview2/). The
build is self-contained, so .NET does not need to be installed. Building and
publishing the image yourself is covered under
[Docker — distribution, not a runtime](#docker--distribution-not-a-runtime).

---

## 🚀 Feature Overview

* **Multi-Shell Support:** Run PowerShell, CMD, and WSL inside a unified interface.
* **Multi-Tab Sessions:** Open multiple independent tabs for different workflows.
* **Integrated AI Assistance (NexusAI):** Generate commands from natural language, explain terminal errors, and chat about your output using Groq's high-speed API.
* **Flows:** Install, update and uninstall developer tools (Git, Node.js, Python, AI CLIs, cloud CLIs…) and run quick system checks, with live, screen-reader-friendly progress. Add your own flows in `flows.json`.
* **API Tester:** Send HTTP requests, organise them in collections, use environments with `{{variables}}`; saved secrets are encrypted.
* **SSH Manager:** Save and connect to remote servers with a single click.
* **Alias & Snippet Managers:** Eliminate repetitive typing with custom shortcuts and commands.
* **Environment Variable Editor:** Set variables for NexusShell and the tabs it opens (this session only; Windows' saved variables are not changed).
* **Theme Manager:** Customize colors with instant live previews (Nexus Dark, Matrix, PowerShell Blue, Solarized).
* **Customizable Shortcut Manager:** Change all global hotkeys to match your personal preferences.

---

## ⌨️ Keyboard Shortcuts Reference

| Shortcut | Action |
|----------|--------|
| `Enter` | Run command (Terminal) / Send message (AI Chat) |
| `Shift + Enter` | Insert new line (Multi-line Terminal & AI Chat input) |
| `F1` | Open Help documentation |
| `F2 / Alt+S` | Open Settings categories |
| `F6 / Escape` | Focus Command Input box / Toggle focus between terminal and input |
| `Ctrl + T` | Open new terminal tab |
| `Ctrl + L` | Clear terminal output |
| `Ctrl + Shift + S` | Toggle Execute / Stop command |
| `Ctrl + F` | Search terminal output |
| `Arrow Keys` | Navigate options (Interactive Menus & Suggestions) |
| `Space / Enter` | Select & confirm option (Interactive Menus & Suggestions) |
| `Escape` | Cancel / Dismiss (Interactive Menus & Suggestions) |

---

## 🛠️ Build from Source

**Requirements:** Windows 10 1903+ (x64), [.NET 10 SDK](https://dotnet.microsoft.com/download), [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

```powershell
git clone https://github.com/Mohammedkhaled96/NexusShell.git
cd NexusShell
dotnet build NexusShell.sln -c Release
# app.manifest requests elevation; for development run through the .NET host:
dotnet NexusShell.App\bin\Release\net10.0-windows10.0.19041.0\NexusShell.App.dll
```

### One-command environment setup

On a fresh machine, let WinGet install the SDK, WebView2 Runtime and Git for you
(run in an elevated terminal from the repository root):

```powershell
winget configure .\.configurations\configuration.dsc.yaml
```

### Everyone builds the same bits

A desktop app cannot run in a container, so reproducibility is enforced by the
build instead — the same packages and compiler settings on every machine:

| File | What it pins |
|---|---|
| `global.json` | The .NET SDK version, so a different SDK fails fast instead of building differently |
| `packages.lock.json`, one per project (`NexusShell.App`, `NexusShell.Core`, `NexusShell.Tests`) | The full resolved NuGet graph of that project, including transitive packages |
| `Directory.Build.props` | The product version (`<NexusShellVersion>`), deterministic builds, warnings as errors, NuGet vulnerability auditing |
| `NuGet.config` | nuget.org only, so a private or local feed cannot alter a restore |

After changing a `PackageReference`, commit that project's updated
`packages.lock.json` alongside it, generated by a restore on Windows. CI restores
with `--locked-mode` and fails if the two disagree.

**Bumping the version:** change `<NexusShellVersion>` in `Directory.Build.props`
(every assembly, the About and Help windows and the update check read it from
there) and `MyAppVersion` in `packaging/installer/version.iss` (both installers).
CI fails if the two differ.

### Tests

```powershell
dotnet test NexusShell.sln -c Release
```

`NexusShell.Tests` (xUnit) targets plain `net10.0` and tests `NexusShell.Core`, the
UI-free logic the app compiles in:

- **Flows** — every built-in flow follows the catalog rules (unique ids, exact winget
  ids that never prompt, harmless winget exit codes treated as success, one detect
  command per tool, commands for both PowerShell and Command Prompt), user flows merge
  safely, and flow output is cleaned (progress bars, PowerShell error records).
- **Groq models** — which model "auto" picks from the live model list.
- **Prompt scanning** — which output tails count as a shell prompt, ANSI/control
  stripping, and the `cmd.exe` prompt arguments.
- **API Tester secrets** — the JSON transform that encrypts tokens, passwords,
  API-key values and secret environment variables on save, decrypts them on
  load, and migrates old plain-text files (tested with a stand-in codec; the
  real DPAPI codec is Windows-only).

What the tests cannot cover: WPF windows, ConPTY, WebView2 and the screen-reader
integration need a Windows desktop session, so the GUI (including the terminal
resize path and the dialogs) remains a manual check.

**Quality gate:** `powershell -NoProfile -ExecutionPolicy Bypass -File eng\quality-check.ps1`
builds, runs the tests and checks the repository rules (lock file, elevation manifest,
version files, linked Core sources, docs links) before you open a pull request. The
rules themselves are in [docs/agents/quality.md](docs/agents/quality.md).

### Docker — distribution, not a runtime

Because the app cannot run in a container, the Docker image does not try to run
it. It **carries** the published `win-x64` build with a SHA-256 checksum for every
shipped file, so a release can be pulled and verified by tag or pinned by digest
from any machine that can reach a registry. The published image is
[`mohammedkhaledmahmoud/nexusshell`](https://hub.docker.com/r/mohammedkhaledmahmoud/nexusshell);
see [Option 3 — Docker](#option-3--docker) for how to use it. This section is
about building and publishing it.

**To publish a new version** (on Windows, from the repository root; replace
`<version>` with the `<NexusShellVersion>` value in `Directory.Build.props`):

```powershell
# 1. Publish the payload to where the Dockerfile copies it from.
dotnet publish NexusShell.App/NexusShell.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish/win-x64

# 2. Build the artifact image (Docker's default Linux mode) and push it.
docker build --build-arg NEXUSSHELL_VERSION=<version> -t mohammedkhaledmahmoud/nexusshell:<version> .
docker push mohammedkhaledmahmoud/nexusshell:<version>
```

Tag and push `latest` as well when the release should become the default
(`docker tag mohammedkhaledmahmoud/nexusshell:<version> mohammedkhaledmahmoud/nexusshell:latest`,
then `docker push mohammedkhaledmahmoud/nexusshell:latest`). The
`NEXUSSHELL_VERSION` build argument only labels the image; it must match
`<NexusShellVersion>` so the tag agrees with the assembly inside. Before pushing,
`docker run --rm mohammedkhaledmahmoud/nexusshell:<version> verify` re-hashes the
payload.

| File | Purpose |
|---|---|
| `Dockerfile` | The published image: Alpine carrying the `win-x64` payload plus `SHA256SUMS`. Built in Docker's default Linux mode from `artifacts/publish/win-x64` |
| `docker/Dockerfile.build` | Optional: compiles from source inside a **Windows** container, so the host needs no .NET SDK |
| `docker/entrypoint.sh` | The image's `extract` / `verify` / `list` / `version` commands |
| `docker-compose.yml` | `docker compose run --rm extract` and `… verify`; `builder` sits behind the `build` profile |

WPF cannot be compiled on Linux, so the default image never compiles anything:
the host runs `dotnet publish` and the image carries the result. To compile inside
a container instead, switch Docker Desktop to Windows containers and use
`docker compose --profile build build builder`. Either way the image ends up with
the same contract — mount a directory, get the build.

### Project layout

| Path | Purpose |
|---|---|
| `NexusShell.App/App.xaml.cs` | Composition root — Generic Host, DI registration, Serilog |
| `NexusShell.App/Services`, `Interfaces` | ConPTY terminal sessions, AI (Groq), config, sounds, notifications |
| `NexusShell.App/ViewModels`, `Views` | MVVM windows and view models |
| `NexusShell.App/WebTerminal` | WebView2 renderer: hidden xterm.js parser → accessible HTML blocks; measures the window and sets the console size |
| `NexusShell.Core` | UI-free logic (flow catalog and commands, prompt scanning, Groq model choice, API Tester secret transform, version info). Compiled into the app as linked sources, and tested on its own |
| `NexusShell.Tests` | xUnit tests for `NexusShell.Core` |
| `packaging/installer` | Inno Setup scripts; `version.iss` holds the installer version |
| `packaging/winget` | Windows Package Manager manifests |
| `eng/quality-check.ps1` | Local quality gate: build, tests, repository rules, smell scan |
| [`AGENTS.md`](AGENTS.md) | Start here to contribute (people and AI coding agents): the rules and a catalog of instruction files per feature. `CLAUDE.md` and `.github/copilot-instructions.md` point to it |
| [`docs/agents/`](docs/agents/architecture.md) | Architecture, quality rules, testing, review checklist, SonarQube setup, and one instruction file per feature (for example [adding a flow](docs/agents/features/flows.md)) |
| `.claude/agents/quality-reviewer.md` | Read-only Claude Code subagent that reviews changes in SonarQube's terms |

### CI/CD

| Workflow | Runs on | What it does |
|---|---|---|
| **CI** | push, pull request | Version consistency and repository checks, locked restore, build and test on `windows-latest` |
| **CodeQL** | push, pull request, weekly | Security analysis of C# and JavaScript |
| **Sonar** | push, pull request (once configured) | SonarQube Cloud analysis with test coverage and a quality gate; skipped until a token is set up ([how](docs/agents/sonarqube.md)) |
| **Security** | push, pull request | TruffleHog secret scan, vulnerable NuGet check, dependency review |
| **Release** | `v*` tag | Self-contained win-x64 build, zip + SHA256 attached to the GitHub release |
| **Publish to WinGet** | release published | Opens a pull request on `microsoft/winget-pkgs` updating `MF.NexusShell` with `NexusShell_Silent_Setup.exe` |

Dependabot keeps NuGet packages and GitHub Actions up to date.

---

## 🔒 Security

- Your AI API key is **encrypted with Windows DPAPI** in `%AppData%\NexusShell\settings.json` — it is never stored in plain text or committed to the repository.
- The **API Tester** files are DPAPI-encrypted too: bearer tokens, basic-auth passwords, API-key values and environment variables marked secret are encrypted in `collections.json`, `environments.json` and `history.json` under `%AppData%\NexusShell\ApiTester`. Files written by older versions are re-saved encrypted the first time they are read. **Export** writes a plain JSON file to the place you choose, so treat an exported collection as a secret if it contains credentials.
- The API Tester always validates TLS certificates; there is no option to accept invalid ones.
- No telemetry; terminal input, interactive-prompt contents and secrets are never logged.
- Report vulnerabilities privately — see [SECURITY.md](SECURITY.md).

---

## 👥 Developers

* **Farid Mohammed** (Core Developer)
* **Mohammed Khaled** (Core Developer)

---

<div align="center">

**NexusShell — Making the terminal work for everyone.**

</div>
