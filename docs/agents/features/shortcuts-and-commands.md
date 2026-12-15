# Keyboard shortcuts and main-window commands

**Menu:** Managers → Shortcut Manager. Users can bind keys to any command the main
window exposes.

## Files

| File | Role |
|---|---|
| `ViewModels/MainViewModel.cs` | Every main-window `ICommand` property; `GetAvailableCommands()` (what the Shortcut Manager offers); `ApplyShortcuts(window)`; `BuiltInShortcuts` |
| `Models/AppSettings.cs` → `Shortcuts` | Default user-editable shortcuts (`F1`, `F2`, `Ctrl+Shift+C/S/R`, `Ctrl+P/N`, `Ctrl+Left/Right`) |
| `Models/Shortcut.cs` | `Key`, `Modifiers`, `CommandName`, display text |
| `ViewModels/ShortcutManagerViewModel.cs`, `AddEditShortcutViewModel.cs` and their windows | Editing UI |
| `Views/MainWindow.xaml` | Menus (`Command="{Binding …}"`, `InputGestureText`) |

## How shortcuts bind

`ApplyShortcuts` looks up each `Shortcut.CommandName` as a **property name** on
`MainViewModel` by reflection and adds a `KeyBinding`. Then the `BuiltInShortcuts`
(`Ctrl+T`, `Ctrl+O`, `Ctrl+L`, `Ctrl+F`, `F5`, `F1`, `F2`) are bound unless the user used
those keys. Unknown names are logged and skipped.

One key is system-wide rather than a window binding: **Ctrl+`** shows or hides
NexusShell from any app. `MainWindow` registers it with `RegisterHotKey`
(`NativeMethods.QUAKE_HOTKEY_ID`) and handles `WM_HOTKEY`; it can't be rebound in the
Shortcut Manager.

## How to: add a main-window command

1. Add `public ICommand MyThingCommand { get; }` to `MainViewModel` and create it in the
   constructor (`new RelayCommand(_ => …, _ => canRun)`).
2. Add `"MyThingCommand"` to `GetAvailableCommands()` (the name must match the property
   exactly) so users can give it a shortcut.
3. Add a menu item in `MainWindow.xaml` with an access key (`_`), an
   `AutomationProperties.Name` that says what it does, and `InputGestureText` if it has
   a default key.
4. For a **default** key: add it to `AppSettings.Shortcuts` (user-changeable) or to
   `BuiltInShortcuts` (always bound). Check the key is free in the main window and
   isn't a screen-reader key (avoid `Insert`/`CapsLock` combinations; NVDA and JAWS use them).
5. Document it in Help (section 6) and the README shortcut table.

## Rules

- Renaming a command property breaks users' saved shortcuts — keep the old name or
  migrate `settings.json`.
- A letter key needs a modifier (WPF rejects bare letters as gestures).
- Every command must also be reachable from a menu (discoverable without the shortcut).

## Verify

Open Shortcut Manager → the command is listed; bind a key → it works; restart → still bound.
