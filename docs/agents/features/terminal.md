# Terminal — tabs, shells, ConPTY, output and input

The core of NexusShell: each tab runs a real shell in a Windows pseudo console (ConPTY)
and shows its output as accessible HTML command blocks. This is the most
regression-sensitive area of the app — change it in small steps and test by hand.

## Files

| File | Role |
|---|---|
| `Services/TerminalSession.cs` (`ITerminalSession`) | Win32 ConPTY: creates the pseudo console and pipes, starts the shell, `WriteInput` (text + Enter), `WriteRawInput` (raw bytes), resize, reader thread, child-process tracking |
| `ViewModels/TerminalTabViewModel.cs` | One tab: starts the profile's shell, aliases, command blocks, completion detection, output history, `RunScript`, interactive prompts |
| `ViewModels/MainViewModel.cs` | Tabs, profiles, menus/commands, shortcuts, suggestions, AI entry points |
| `Views/MainWindow.xaml(.cs)` | Command input box and the keyboard router (what each key does while idle vs. while a program runs) |
| `Views/TerminalView.xaml(.cs)` | WebView2 host; message bridge to the page |
| `WebTerminal/terminal.html` | Hidden xterm.js parses VT output → accessible command blocks; TUI item announcements; grid measuring |
| `WebTerminal/xterm.js` | Third-party VT parser (do not edit; excluded from CodeQL and Sonar) |
| `NexusShell.Core/PromptScan.cs` | Prompt recognition (`PromptDetect`, `LooksLikePrompt`, `StripForPromptScan`), cmd start arguments |
| `Services/PowerShellCompletionService.cs` | Real PowerShell tab completion from a background runspace |
| `Services/SuggestionService.cs`, `Services/CommandHistory.cs` | Command suggestions and history |
| `NexusShell.Core/CommandHistoryBuffer.cs` | The shared history (`CommandHistoryBuffer`) and each tab's Up / Down browsing with its unsent draft (`CommandHistoryBrowser`) — tested in `CommandHistoryBufferTests` |
| `NexusShell.Core/CommandLabel.cs` | A command block's label (first line + line count for a multi-line command) — tested in `CommandLabelTests` |

## How it works

- **Shell start.** The tab takes the selected `ShellProfile` (`settings.json` →
  `Profiles`: PowerShell, CMD, WSL by default). A profile command of `powershell.exe`
  is resolved to its full System32 path. When the folder to open contains `*.dll` files,
  the shell starts in System32 and moves to the folder with `Set-Location` / `cd /d`, so
  those DLLs can't break (`0xc0000142`) or hijack start-up.
- **Input.** `Enter` sends the input box text with `WriteInput`: UTF-8 text, a 50 ms
  pause, then a lone CR — the byte a terminal's Enter key sends. Line breaks inside the
  text become CR too, because bash reads LF as a second Enter. While a program is
  running (`IsCommandRunning`), arrows, Space, Backspace, Escape, Enter and Ctrl+C go to
  the program as raw bytes (`SendRawInput`), and typed characters and pasted text are
  streamed with `SendRawString`, so TUIs (`claude`, `agy`, `fzf`, Inquirer menus) work.
  **Tab is the exception:** it applies the selected suggestion, or else moves focus to
  the output.
- **Shift+Enter** at the idle prompt inserts a line break (`InsertLineBreak` in
  `MainWindow.xaml.cs`; the box keeps `AcceptsReturn="False"` so plain Enter always
  sends, and grows up to `MaxHeight` before it scrolls). It is checked before the
  suggestion list, so it works with the list open (the list closes, and the pending
  completion request is dropped with `MainViewModel.CloseSuggestions`). Sending turns
  each line break into an Enter press, so the lines run one after another — the same
  path as File > Open Script. The block is labelled by `CommandLabel.For`.
- **History.** Up / Down at the idle prompt (no modifier keys) recall history only when
  the caret is on the draft's first / last logical line; otherwise the box moves between
  lines. The commands are shared by all tabs (`ICommandHistory`, a singleton); each tab
  browses them with its own `CommandHistoryBrowser`, which keeps the unsent draft when
  browsing begins and gives it back when Down passes the newest command. If the box no
  longer shows the recalled command (edited or retyped), Up keeps that text as the new
  draft and Down leaves it alone; Down with nothing recalled does nothing.
- **Aliases.** When the whole command equals an alias trigger (ignoring case) it is
  replaced by the alias command before it is sent.
- **Output.** The reader thread decodes UTF-8 statefully and raises
  `RawOutputReceived`; `TerminalView` forwards it to the page, which writes it into a
  hidden xterm.js and turns the result into one accessible block per command (heading +
  live region). Output history is kept in memory with rolling caps (4–5 MB, oldest 20 %
  dropped).
- **When a command finishes** (two paths): the fast path sees a shell prompt in the
  stream while the shell has no extra child processes; the watchdog completes the
  command after 700 ms of silence when the tail looks like a prompt. Constants live at
  the top of `TerminalTabViewModel`.
- **Size.** The page measures how many columns and rows fit and posts `r<cols>x<rows>`;
  the tab resizes ConPTY to match (fallback 120 × 30 on both sides).
- **Completion.** `PowerShellCompletionService` keeps its own background PowerShell
  runspace and calls `CommandCompletion.CompleteInput` (guarded by a `SemaphoreSlim`).
  Results are `CompletionItem`s with the exact replacement range; moving through the
  suggestion list announces the item and its position ("name, 1 of 12").
- **Scripts and flows.** `RunScript(text, label)` runs text as one labelled command
  block; it returns `false` and sends nothing while another command runs.

## How to: common changes

- **Add a shell profile default:** edit `AppSettings.Profiles`. Existing users keep
  their saved list — add migration in `ConfigManager.Load` only if they must get it.
- **Change prompt detection:** change `PromptScan` in Core and add cases to
  `PromptScanTests` first (prompts from PowerShell, cmd, WSL, wrapped prompts, and lines
  that must *not* count, such as program output ending in `>`).
- **Add a key while a program runs:** route it in `MainWindow.xaml.cs` (the
  `IsCommandRunning` branch of the key handler) to `SendRawInput` with the exact bytes
  the existing keys use: Up `ESC [ A`, Down `ESC [ B`, Right `ESC [ C`, Left `ESC [ D`,
  Enter `0x0D`, Escape `0x1B`, Space `0x20`, Backspace `0x08`, Ctrl+C `0x03`. Keep Tab's
  current meaning (suggestion / focus to output) unless you change it on purpose.
- **Add a page ↔ C# message:** add a one-letter type in `terminal.html` and in
  `TerminalView.OnWebMessageReceived`, and list it in [architecture](../architecture.md#talking-to-the-terminal-renderer-webview2).

## Rules

- **Never log input or output text.** `TerminalSession` logs byte counts only.
- Don't block the reader thread or the UI thread; marshal to the UI with `BeginInvoke`.
- ConPTY and xterm.js must agree on the grid size, or lines wrap wrongly.
- Typing in the command box must stay quiet for screen readers: no two-way binding
  echo, no announcement per keystroke.
- Arrow keys at the idle prompt navigate history and announce the loaded command; while
  a program runs they go to the program.
- Keep `xterm.js` untouched; put behaviour in `terminal.html`.

## Verify

Unit tests cover only `PromptScan`. Everything else is manual, on Windows:
1. PowerShell, CMD and WSL tabs start; `dir`, `Get-ChildItem`, `git status` print once,
   without stray control characters; the command completes (prompt sound, input enabled).
2. A long-running command (`ping -n 5 localhost`) streams and completes; Stop works.
3. A TUI (`npm init`, or an AI CLI menu) navigates with arrows and announces items.
4. Resize the window: output re-wraps; no garbled lines.
5. With NVDA (or Accessibility Insights / Inspect), each command block has a heading and
   its output is read once.
