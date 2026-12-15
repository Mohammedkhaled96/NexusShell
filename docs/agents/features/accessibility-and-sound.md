# Accessibility, sound and notifications

NexusShell is built blind-first: many of its users use NVDA or JAWS. A change that
looks fine but reads badly is a bug.

## Files

| File | Role |
|---|---|
| `Services/ScreenReaderAnnouncer.cs` (`IScreenReaderAnnouncer`) | Speaks text directly: NVDA controller API, JAWS COM API, then UI Automation notification events as a fallback. `Announce(text)`, static `Speak`, `AnnounceCheckbox(item, isChecked)` |
| `WebTerminal/terminal.html` | Accessible command blocks; detects the active item in TUI menus and posts it (`a…` messages) |
| `Services/SoundService.cs` (`ISoundService`, `AppSound`) | Short UI sounds; one `MediaPlayer` per sound so they overlap without cutting each other off; played on the UI dispatcher (`BeginInvoke`, never blocking) with per-sound volume and minimum gaps |
| `Audios/*.wav` | Sound files, copied to the output folder (`Content Include="Audios\*.wav"`) |
| `Services/NotificationService.cs` (`INotificationService`) | Windows toast when a long command completes |
| `Views/FlowsManagerWindow.xaml(.cs)` | Reference implementation of an off-screen live region |

## Announcing status — the live-region pattern

```xml
<TextBlock x:Name="LiveRegion" Text="{Binding LiveStatus}"
           AutomationProperties.LiveSetting="Assertive" Width="1" Height="1" Opacity="0"/>
```

```csharp
// After LiveStatus changes:
var peer = UIElementAutomationPeer.FromElement(LiveRegion) ?? UIElementAutomationPeer.CreatePeerForElement(LiveRegion);
peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
```

- The Flows window uses `Assertive` because its updates answer the user's own action;
  use `Polite` for background updates that may wait until the screen reader is quiet.
- Announce **changes of state** once (started, step 2 of 4, finished, failed), not every
  output line or every keystroke.
- Use `IScreenReaderAnnouncer.Announce` for things outside a window's own live region
  (terminal events, TUI selections).
- Wrap announcement code in `try/catch`: it is best-effort and must never crash.
- `AnnounceCheckbox` says "checked/unchecked" in Arabic when the UI language is Arabic
  or the item text contains Arabic. Keep new spoken words localisable the same way.

## Sounds

`AppSound` values: `KeyType`, `CommandSent`, `CommandCompleted`, `Output` (throttled
220 ms), `OpenManager`, `OpenAI`, `OpenSettings`, `Toggle`, `CloseWindow`, `Error`,
`NewTab`, `Notify`. Each maps to a file, a volume scale and a minimum gap in
`SoundService`. Sounds respect `EnableSoundEffects` and `SoundEffectsVolume`. Every
button click already plays a sound through a class handler in `App.xaml.cs`; don't add
a second one to a new button.

**Add a sound:** add the enum value (with a comment saying when it plays), a map entry
(`file`, `scale`, `minGapMs`) in `SoundService`, and the `.wav` in `Audios/` (short,
quiet, 16-bit PCM). Play it with `_soundService.Play(AppSound.X)`; never let a sound
failure surface.

## Rules for every UI change

- Every interactive control has an accessible name; icon-only buttons always do.
- Every action works from the keyboard, with a visible focus indicator.
- Don't steal focus while the user types; move focus only in response to their action.
- Information is never carried by colour or sound alone — there is always text.
- Keep text plain: no decorative Unicode in names or announcements (screen readers read
  "black right-pointing triangle"); symbols in visible log text are fine when the line
  also has words.
- Don't use `Insert` or `CapsLock` combinations for shortcuts (screen-reader keys).
- Right-to-left text (Arabic) must read correctly in output and announcements.

## Verify

With NVDA running (or Accessibility Insights for Windows / Inspect.exe): Tab through
the change and check each name and role; run the action and confirm one clear
announcement; check sounds are present but never cut off speech.
