# Environment variables manager

**Menu:** Managers → Environment Variables. Lists, adds, edits and deletes environment
variables **of the NexusShell process**. Terminal tabs and flows started afterwards
inherit them. They are not saved: they are gone when NexusShell restarts, and the
Windows user and system variables are not changed.

## Files

| File | Role |
|---|---|
| `ViewModels/EnvEditorViewModel.cs`, `Views/EnvEditorWindow.xaml(.cs)` | List and actions (`Environment.SetEnvironmentVariable(…, EnvironmentVariableTarget.Process)`) |
| `ViewModels/AddEditEnvViewModel.cs`, `Views/AddEditEnvWindow.xaml(.cs)` | Add/edit dialog |
| `Models/EnvVariable.cs` | Name/value model |

## Rules

- Keep the scope honest in the UI and Help text: process scope only. If persistent
  user/system variables are ever added, make the scope an explicit choice, ask before
  changing machine-wide values (the app runs elevated), and broadcast
  `WM_SETTINGCHANGE` so other apps notice.
- Never log variable values (they often hold tokens).
- Validate names before calling `SetEnvironmentVariable`. Today only empty names are
  rejected (`AddEditEnvViewModel`); a name with `=` fails inside `EnvEditorViewModel`'s
  generic catch. New code should reject `=` (and leading/trailing spaces) with a clear
  message.

## Verify

Add `NS_TEST=1`, open a new tab, run `echo $env:NS_TEST` (PowerShell) or `echo %NS_TEST%`
(cmd) → `1`. Restart NexusShell → gone.
