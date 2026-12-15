# Help, About, update check and support

## Files

| File | Role |
|---|---|
| `ViewModels/HelpViewModel.cs`, `Views/HelpWindow.xaml(.cs)` | The in-app manual (F1): one plain-text document built in `GetHelpText()`, numbered sections |
| `ViewModels/AboutViewModel.cs`, `Views/AboutWindow.xaml(.cs)` | Version, credits, "What's new" |
| `NexusShell.Core/AppInfo.cs` | `AppInfo.Version` / `VersionShort`, read from the assembly (set by `Directory.Build.props`) |
| `ViewModels/MainViewModel.cs` → update check | `FetchLatestReleaseAsync` reads `https://api.github.com/repos/Mohammedkhaled96/NexusShell/releases`; a silent check at start-up (when `AutoCheckUpdates` is on and `NextUpdateCheck` has passed) and Help → Check for Updates share it |
| `ViewModels/UpdateAvailableViewModel.cs`, `Views/UpdateAvailableWindow.xaml(.cs)` | "A new version is available" window (opens only `https` release links) |
| `ViewModels/SupportViewModel.cs`, `Views/SupportWindow.xaml(.cs)` | Support form that opens a `mailto:` link |

## Keeping the Help text right

The Help text is the user manual and is read with a screen reader, so it must match the
app:

- **When you add or change anything user-visible** (menu item, shortcut, manager,
  setting), update the matching section: 3 (menus), 4 (API Tester), 5 (accessibility),
  6 (keyboard shortcuts). Use plain ASCII layout — it is read line by line.
- Keep the README feature list and shortcut table in step with it.
- Never hard-code the version: use `AppInfo.VersionShort`.

## Rules

- The only automatic network calls are the update check and the AI provider the user
  configured. Don't add others (no telemetry).
- Update and download links must be validated as `https://` before `Process.Start`
  with `UseShellExecute = true`.

## Verify

F1 opens Help and the new text is there; About shows the current version; Help → Check
for Updates reports "up to date" or opens the update window (offline: a clear error).
