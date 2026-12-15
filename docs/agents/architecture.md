# Architecture

How NexusShell is put together. Read this once before your first change; the feature
files go deeper into each area.

## The big picture

```
                 ┌──────────────────── Generic Host (App.xaml.cs) ────────────────────┐
                 │ DI container · Serilog · IConfigManager · IHttpClientFactory("groq") │
                 └─────────────────────────────────────────────────────────────────────┘
 Command input ─► MainWindow ─► MainViewModel ─► TerminalTabViewModel ─► ITerminalSession ─► ConPTY ─► shell
 (WPF TextBox)                                        ▲  raw VT bytes (reader thread)            (powershell,
                                                      │                                          cmd, wsl …)
 WebTerminal/terminal.html ◄── TerminalView ◄── RawOutputReceived / CommandStarted / CommandCompleted
 (WebView2: hidden xterm.js parses VT → accessible HTML command blocks, live regions, TUI announcements)

 Side services: AIService → api.groq.com · ApiTesterService → any HTTP API · FlowRunner → background
 cmd/PowerShell processes · ConfigManager ↔ %AppData%\NexusShell\settings.json · SoundService ·
 NotificationService (toasts) · ScreenReaderAnnouncer (NVDA / JAWS / UIA) · PowerShellCompletionService
```

## Projects

| Project | Target | Role |
|---|---|---|
| `NexusShell.App` | `net10.0-windows10.0.19041.0`, WPF, `WinExe` | The application. MVVM, DI, ConPTY, WebView2. Elevated (`app.manifest` → `requireAdministrator`). |
| `NexusShell.Core` | `net10.0` | Platform-neutral logic: prompt scanning, flow catalog and command helpers, Groq model selection, API Tester secret transform, version info. No WPF, no Windows-only APIs. |
| `NexusShell.Tests` | `net10.0`, xUnit | Tests for `NexusShell.Core`. Runs on any OS. |

### NexusShell.Core and the link pattern

`NexusShell.App` does **not** reference `NexusShell.Core` as a project. It compiles the
same source files as links:

```xml
<Compile Include="..\NexusShell.Core\FlowCatalog.cs" Link="Core\FlowCatalog.cs" />
```

A project reference would add a `"type": "Project"` entry to the app's
`packages.lock.json`, which CI restores in locked mode — so the lock file must not
change. The tests reference the Core project, so the shipped binary and the tests
compile identical code.

**Adding a Core file:** create it in `NexusShell.Core/` (namespace `NexusShell.Core`,
explicit `using`s, no WPF or `Microsoft.Win32`), add a `<Compile Include=… Link=…/>`
line to `NexusShell.App.csproj` (keep the list sorted), and add tests in
`NexusShell.Tests`. `eng/quality-check.ps1` fails if a Core file is not linked.

## Startup and dependency injection

`App.xaml.cs` is the composition root:

- Builds a Generic Host with Serilog (async file sink in `%AppData%\NexusShell\logs`,
  console sink for development).
- Registers services. Long-lived services are **singletons** (`IConfigManager`,
  `IAIService`, `IFlowLibrary`, `IFlowRunner`, `ISoundService`, `MainViewModel`…);
  each terminal tab gets its own **transient** `ITerminalSession`; most windows and
  their view models are transient.
- A named `HttpClient` (`"groq"`) with resilience handlers is used by `AIService`.
- `DispatcherUnhandledException` logs an unexpected UI exception as fatal, shows a
  message and shuts the app down — so every expected failure must be caught where it
  happens.
- At start-up the Explorer context menu ("Open in NexusShell", `HKCU\Software\Classes\Directory\…`)
  is synced with the `EnableDirectoryContext` setting and the current executable path.
- A class handler for `ButtonBase.ClickEvent` plays the click sound for every button
  in every window, so new buttons get it for free.
- `MainWindow` registers the system-wide **Ctrl+`** hotkey (`RegisterHotKey`, Quake
  style): it shows or hides NexusShell from anywhere.

To add a service: define `Interfaces/IMyService.cs`, implement `Services/MyService.cs`,
register it in `App.xaml.cs` with the right lifetime, and take it through the
constructor. Avoid resolving services from `IServiceProvider` in new code when a
constructor parameter can do it (`WindowService` is the deliberate exception: it builds
windows on demand).

## MVVM conventions

- View models derive from `ViewModelBase` (CommunityToolkit.Mvvm `ObservableObject`):
  use `SetProperty(ref _field, value)` and `OnPropertyChanged(nameof(X))`.
- Commands are `RelayCommand` (`NexusShell.App/Commands`). `CanExecute` is re-queried
  through `CommandManager.RequerySuggested`; call `CommandManager.InvalidateRequerySuggested()`
  after state changes that happen off the UI's input events.
- Views bind to view models; code-behind only handles view concerns (focus, scrolling,
  keyboard routing, accessibility events).
- Windows are opened by `IWindowService` (`Services/WindowService.cs`). Manager windows
  are single-instance, owned by the main window, fade in, and play the open/close sounds —
  see [windows-and-managers](features/windows-and-managers.md).
- Dialogs (message boxes, file pickers) go through `IDialogService` so view models stay testable.
- Manager view models with editable lists implement `IHasUnsavedChanges`; the window
  calls `UnsavedChangesPrompt.Attach(...)` to ask before closing with unsaved edits.

## Threading

| Thread | Who runs there | Rule |
|---|---|---|
| UI (Dispatcher) | Views, view models, `ObservableCollection` changes, sound playback (`SoundService` posts each sound with `BeginInvoke`; `MediaPlayer` needs the UI thread) | Never block it: no `.Result`, `.Wait()`, `Thread.Sleep`, synchronous I/O or process waits. |
| ConPTY reader thread | `TerminalSession.ReadOutputLoop` | Raises output events; subscribers marshal to the UI with `Dispatcher.BeginInvoke`. |
| Thread pool | `async` service work (HTTP, flows, file I/O) | Use `async`/`await` and `CancellationToken`; `ConfigureAwait(false)` in services that don't touch UI. |

`IProgress<T>` created on the UI thread (e.g. in `FlowsManagerViewModel`) marshals
progress back to the UI automatically.

## Where data is stored

Everything lives under `%AppData%\NexusShell\` (per user):

| File | Contents | Owner |
|---|---|---|
| `settings.json` | `AppSettings`: shell profiles, AI settings (API key DPAPI-encrypted), aliases, snippets, SSH connections, themes, shortcuts, display options | `ConfigManager` |
| `flows.json` | The user's own flows only (built-in flows are rebuilt from `FlowCatalog` at every start) | `FlowLibrary` |
| `ApiTester\collections.json`, `environments.json`, `history.json` | API Tester data; secrets DPAPI-encrypted | `ApiTesterService` |
| `logs\log-YYYYMMDD.txt` | Serilog logs (never contain input or secrets) | Serilog |

`ConfigManager.Save` writes to a temporary file and swaps it in, so a crash never
leaves a half-written `settings.json`; a corrupt file is moved aside and defaults load.

## Talking to the terminal renderer (WebView2)

`Views/TerminalView.xaml.cs` hosts `WebTerminal/terminal.html`. C# → page uses
`PostWebMessageAsString` and `ExecuteScriptAsync`. Page → C# messages are strings whose
**first character is the type**:

| Prefix | Meaning |
|---|---|
| `R` | Page ready — flush buffered output |
| `r` | Renderer measured its grid (`r<cols>x<rows>`) — resize ConPTY to match |
| `a` | Announce a TUI item (`a[chk:1]…` checked, `a[chk:0]…` unchecked, else plain) |
| `i` | Interactive prompt result (JSON) |
| `d` | Prompt detected by the page (JSON) |
| `f` | Move focus to the command input (F6 / Escape) |

Add new message types the same way and document them here and in
[terminal](features/terminal.md).

## Logging and errors

- Inject `ILogger<T>`; use message templates (`"Saved {Count} flows"`), not interpolation.
- **Never** log command input, terminal output that may contain secrets, API keys,
  tokens, passwords or request bodies. Log sizes and outcomes instead.
- Cosmetic subsystems (sound, visual effects, screen-reader announcements) must never
  throw: they catch and ignore their own failures. Everything else catches specific
  exceptions, logs them, and tells the user what to do.
