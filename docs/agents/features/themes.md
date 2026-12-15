# Themes and appearance

**Menu:** Managers → Theme Manager; Settings → Appearance (font family, size, colours).

## Files

| File | Role |
|---|---|
| `Models/AppSettings.cs` → `TerminalTheme` (`Name`, `Background`, `Foreground`, `Accent`), `Themes`, `CurrentThemeName`, `FontFamily`, `FontSize`, `TextColor`, `BackgroundColor` | Model and the four built-in themes (Nexus Dark, Matrix, PowerShell Blue, Solarized) |
| `ViewModels/ThemeManagerViewModel.cs`, `Views/ThemeManagerWindow.xaml(.cs)` | Picking a theme applies it live to `MainViewModel` brushes and saves it |
| `Themes/MicroInteractions.xaml` | Shared WPF interaction styles and animations |

## How to: add a built-in theme

Add a `TerminalTheme` to the `Themes` default list. Existing users keep their saved
list, so they only get it after a reset — add a merge in `ConfigManager.Load` if they
must see it.

## Rules

- **Contrast:** foreground on background must be at least 4.5:1 (WCAG AA). Check any
  new theme with a contrast checker; many users of this app have low vision.
- Colours are `#RRGGBB` strings. New code must parse them with a fallback so a bad
  value in `settings.json` can't crash the app (`ThemeManagerViewModel.ApplyTheme`
  currently converts without one).
- Don't convey state by colour alone anywhere in the UI (add text or an icon with a name).

## Verify

Switch themes in the Theme Manager: the terminal updates immediately; restart keeps the
choice; text stays readable.
