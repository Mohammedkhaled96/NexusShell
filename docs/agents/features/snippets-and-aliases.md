# Snippets and aliases

**Menu:** Managers → Snippet Manager, Alias Manager.

- **Aliases** are short triggers for longer commands. When a typed command equals a
  trigger (whole command, ignoring case), `TerminalTabViewModel` sends the alias command
  instead. Defaults: `gs` → `git status`, `ll` → `Get-ChildItem -Force`.
- **Snippets** are saved command blocks (name, command, category) kept for reuse. The
  manager lists, adds and deletes them; nothing else in the app reads them yet.

## Files

| File | Role |
|---|---|
| `Models/AppSettings.cs` → `AliasConfig` (`Trigger`, `Command`), `Snippet` (`Name`, `Command`, `Category`) | Model and defaults, saved in `settings.json` |
| `ViewModels/AliasManagerViewModel.cs`, `Views/AliasManagerWindow.xaml(.cs)` | Alias editor |
| `ViewModels/SnippetManagerViewModel.cs`, `Views/SnippetManagerWindow.xaml(.cs)` | Snippet editor |
| `ViewModels/IHasUnsavedChanges.cs`, `Views/UnsavedChangesPrompt.cs` | "Save changes before closing?" prompt |

## Rules

- Both managers implement `IHasUnsavedChanges` (compare a JSON snapshot of the list)
  and their windows call `UnsavedChangesPrompt.Attach(...)`. Keep that for any new
  editable list.
- Alias defaults must work in the default shell (PowerShell): `ls -la` does not.
- Don't expand aliases inside longer commands or arguments — only whole-command matches.
- Save through `IConfigManager.Save` (load the current settings first so other
  sections aren't overwritten).

## Verify

Add, edit and delete an entry; close with unsaved changes (prompt appears); restart
(entries kept); type an alias trigger in a tab (the alias command runs).
