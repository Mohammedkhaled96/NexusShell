# Adding a window or manager

How every manager window (Flows, Snippets, Aliases, SSH, Themes, Environment
Variables, API Tester, Shortcuts) is built, so a new one looks, sounds and behaves the
same — including for screen-reader and keyboard users.

## Checklist for a new manager

1. **Model** in `Models/` (or `NexusShell.Core` if it has logic worth testing).
   Persisted data goes in `AppSettings` (small lists) or its own file under
   `%AppData%\NexusShell\` with an atomic save (temp file + replace).
2. **View model** `ViewModels/MyManagerViewModel.cs` deriving from `ViewModelBase`.
   Take services through the constructor. Commands are `RelayCommand`s. Implement
   `IHasUnsavedChanges` if the user edits a list and saves explicitly; implement
   `IDisposable` if it owns timers, cancellation sources or event subscriptions.
3. **View** `Views/MyManagerWindow.xaml(.cs)`: constructor takes the view model and sets
   `DataContext`; code-behind handles only focus, keyboard routing and accessibility
   events. Call `UnsavedChangesPrompt.Attach(this, viewModel, "my items")` when step 2
   implemented `IHasUnsavedChanges`.
4. **Open it** from `IWindowService`: add `void ShowMyManagerWindow();` to
   `Interfaces/IWindowService.cs` and implement it in `Services/WindowService.cs` the
   way `ShowFlowsManagerWindow` does — single instance (`Activate()` if already open),
   `Owner = Application.Current.MainWindow`, `VisualEffects.FadeInWindow(window)`,
   `PlaySound(AppSound.OpenManager)` on open and `AppSound.CloseWindow` on close.
5. **Command and menu:** add `OpenMyManagerCommand` to `MainViewModel`, list it in
   `GetAvailableCommands()`, and add a menu item under Managers in `MainWindow.xaml` with
   an access key and an `AutomationProperties.Name` — see
   [shortcuts-and-commands](shortcuts-and-commands.md).
6. **Document:** a feature file in `docs/agents/features/`, a catalog row in
   `AGENTS.md`, the Help text (Managers menu) and the README feature list.

## Window rules

- **Keyboard:** everything reachable with Tab/Shift+Tab in a sensible order; `Escape`
  closes (or clears a search box first); `Enter` runs the primary action; a visible
  focus ring on every focusable control; initial focus on the first useful control
  (set it in `Loaded`).
- **Names:** every button, list, text box and icon has an accessible name — visible
  text, `Label Target=`, or `AutomationProperties.Name`. Names say what happens ("Run
  Install Git"), not just "Run". Headings use `AutomationProperties.HeadingLevel`.
- **List items:** give items an `AutomationProperties.Name` through
  `ItemContainerStyle` (BasedOn the existing style — an `ItemContainerStyle` replaces an
  implicit style).
- **Status:** announce progress and results through one live region (see
  [accessibility-and-sound](accessibility-and-sound.md)), not message boxes.
- **Long work** runs async with a Stop/Cancel button; closing while busy asks first.
- **Dark theme:** reuse the existing brushes and button styles from a sibling window;
  check text contrast (≥ 4.5:1) and the disabled state.
- **Sizes:** set `MinWidth`/`MinHeight`; layouts must survive 125–200 % scaling.
- **Bindings to read-only properties** must be `Mode=OneWay` (WPF throws for TwoWay on
  `ProgressBar.Value`, `TextBox.Text` and similar).

## Verify

Open the window from the menu and from its shortcut; Tab through every control and
listen to (or inspect) each name; Escape closes; reopen while open activates the same
window; resize to the minimum size; switch to a high-contrast theme and check nothing
disappears.
