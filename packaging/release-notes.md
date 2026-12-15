# ⚡ NexusShell v4.1.2

A quality release: a rebuilt Flows manager, fourteen fixes across the terminal, shortcuts, managers and accessibility, safer flow execution, and a test suite and quality gate behind every change.

---

### 🧰 Flows manager, rebuilt
* Install, update and uninstall **33 developer tools in 6 categories** (Git, Node.js, Python, AI CLIs, cloud CLIs and more), or run quick system checks.
* Each tool shows whether it is installed and which version.
* Search, **Show commands**, progress with **Stop**, a step log that shows PowerShell errors and warnings, **Type in terminal**, and your own flows in `flows.json`.

### 🖥️ Terminal
* **`Shift + Enter` now starts a new line** in the Command Input box at the prompt; `Enter` runs all the lines in order. Up and Down move between the lines, and Down past your newest command brings back what you were typing.
* The output view follows new text only while you are at the bottom.
* Switching shell starts a clean view numbered from Command 1; output that arrives before a command block starts is no longer lost.
* Commands complete even when the shell already had child processes; text pasted while a program runs reaches that program.
* **Find in Output** (`Ctrl + F`) opens.

### ⌨️ Shortcuts, settings and managers
* `Ctrl + T`, `Ctrl + O`, `Ctrl + L` and `F5` keep working after your own shortcuts load.
* Settings apply as soon as you press **Save**.
* The Alias, Snippet and SSH managers save deletions and ask before closing with unsaved changes.
* New installs get an `ll` alias that works in PowerShell (`Get-ChildItem -Force`). If you are upgrading, your `ll` still runs `ls -la`; change it in the Alias Manager if you use PowerShell.

### ♿ Accessibility and messages
* Lists announce item names instead of internal type names.
* No blocking box before the update check; the API Tester marks a 404 as a failure; Ask AI keeps its dialog open when the request is empty.

### 🔒 Security and quality
* API Tester tokens, passwords and secret variables are encrypted at rest with Windows DPAPI.
* Flows start system tools by their full path and run in your profile folder.
* The Groq `auto` model is chosen from the models your key can use.
* 188 unit tests, a local quality gate (`eng/quality-check.ps1`) and SonarQube analysis support; contributor and AI-agent instructions in `AGENTS.md`.

---

### 📦 Downloads (self-contained — no .NET runtime needed)
* **`NexusShell_Setup.exe`** — standard installer.
* **`NexusShell_Silent_Setup.exe`** — silent installer (used by WinGet).
* **`NexusShell-v4.1.2-win-x64.zip`** — portable build.
* A `.sha256` file for each download.

**Also available:** `winget install MF.NexusShell` (once the WinGet update is approved), and `docker run --rm -v "${PWD}\out:/out" mohammedkhaledmahmoud/nexusshell:4.1.2` to extract the build with checksums.

Requires Windows 10 1903+ (x64) and the WebView2 runtime.
