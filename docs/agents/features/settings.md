# Settings and settings.json

**Menu:** Settings (F2). Categories: General, Appearance, Integration, AI.

## Files

| File | Role |
|---|---|
| `Models/AppSettings.cs` | The whole settings model (profiles, AI, aliases, snippets, SSH, themes, display, shortcuts, update check) with defaults |
| `Services/ConfigManager.cs` (`IConfigManager`) | `Load()` / `Save(settings)` for `%AppData%\NexusShell\settings.json`; DPAPI for the API key; atomic save; corrupt-file recovery |
| `Services/SecretProtector.cs` | DPAPI (`CurrentUser`) protect/unprotect with a recognisable prefix |
| `Services/RegistryManager.cs` | Explorer context menu ("Open in NexusShell", `HKCU\Software\Classes\Directory\shell\NexusShell` and `Directory\Background\shell\NexusShell`), file handler, run at startup |
| `ViewModels/SettingsViewModel.cs`, `Views/SettingsWindow.xaml(.cs)` | The Settings window |
| `NexusShell.App/settings.json` | Shipped defaults (empty API key — never commit a real key) |

## How to: add a setting

1. Add a property with a safe default to `AppSettings` (or a nested config class).
   Missing properties in older files take the default, so no migration is needed for
   additive changes.
2. Expose it in `SettingsViewModel` (load in the constructor, write back on save) and
   add the control to the right category in `SettingsWindow.xaml` with a label
   (`Label Target=` or `AutomationProperties.LabeledBy`/`Name`).
3. Read it where it is used. If it must apply live, raise a change from the view model
   or re-read after the Settings window closes (see `ShowSettingsWindow(onClosed:)`).
4. If it is a **secret**, encrypt it in `ConfigManager.Save` and decrypt in `Load`
   like `AI.ApiKey`.
5. Add it to the Help text (section 3, Settings menu).

## Rules

- Never rename or remove a saved property without a migration in `ConfigManager.Load`.
- `Save` must stay atomic (temp file + replace). Don't write `settings.json` from
  anywhere but `ConfigManager`.
- Registry writes follow the user's choices in the Integration category. Note that
  every start-up syncs the Explorer context-menu keys with `EnableDirectoryContext`
  (on by default) **and the running executable's path** — so starting a development
  build re-points the menu at that build (see [testing](../testing.md)).
- Defaults must be safe for a first run with no network and no API key.

## Verify

Change the setting, close and reopen Settings (value kept), restart the app (value
kept), and inspect `settings.json` (secrets are ciphertext).
