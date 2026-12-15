# SSH manager

**Menu:** Managers → SSH Manager. Saves SSH connections (name, host, port, user) and
connects by typing `ssh user@host -p port` into the current tab.

## Files

| File | Role |
|---|---|
| `Models/AppSettings.cs` → `SSHConnection` | `Name`, `Host`, `Port` (22), `User`; saved in `settings.json` |
| `ViewModels/SSHManagerViewModel.cs`, `Views/SSHManagerWindow.xaml(.cs)` | Editor and Connect (through `ICommandProvider` → `MainViewModel.SendCommand`) |

## Rules

- **Host and user are validated** (`IsSafeSshToken`) when you press **Connect**, before
  they are put on a command line, so a saved value can't inject extra shell commands
  (Sonar S2076). Saving does not validate yet — keep the Connect check for any new
  field that reaches the command line (validating on save as well would be better).
- No passwords or private keys are stored. Authentication is left to `ssh` (keys,
  agent, or its own password prompt in the terminal).
- Implements `IHasUnsavedChanges` like the other list editors.

## Verify

Save a connection with an invalid host (`a;b`, spaces) and press Connect — it is
refused with a clear message and nothing is typed into the terminal.
Connect to a reachable host — the command appears in the tab and `ssh` prompts there.
