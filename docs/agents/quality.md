# Quality rules

Every change must meet these rules. They follow SonarQube's model — **Reliability**
(bugs), **Security** (vulnerabilities and hotspots), **Maintainability** (code smells) —
plus the two things Sonar can't see in this app: **accessibility** and **UI
responsiveness**. Rule ids in brackets are the Sonar C# rules that catch the problem,
so a finding from SonarQube Cloud, the `quality-reviewer` agent or a human reviewer
means the same thing.

The approach is **Clean as You Code**: new and changed code must be clean. Older code
that breaks a rule is fixed when you touch it for your task, not in unrelated sweeps.

## Quality gate (new code)

| Measure | Required |
|---|---|
| Build | 0 warnings, 0 errors (`TreatWarningsAsErrors`) |
| Tests | All pass; new logic in `NexusShell.Core` has tests |
| New bugs / vulnerabilities | 0 |
| Security hotspots in new code | 100 % reviewed (fixed, or explained in a comment as safe) |
| Coverage on new Core code | ≥ 80 % (the WPF app is excluded from coverage) |
| Duplicated lines in new code | ≤ 3 % |
| Maintainability of new code | No Blocker/Critical/Major smells |

`eng/quality-check.ps1` checks what can be checked locally; the Sonar workflow checks
the rest once it is enabled ([sonarqube.md](sonarqube.md)).

## Severity — what blocks a change

| Severity | Meaning | Examples | Action |
|---|---|---|---|
| **Blocker** | Crash, data loss, security hole, or app can't be used with a screen reader | Unhandled exception on the UI thread, secret written in plain text, TLS check disabled, control with no accessible name in a main flow | Must fix |
| **Critical** | Wrong behaviour or a likely failure | Blocking call on the UI thread, leaked process or handle, command injection path, missing cancellation for long work | Must fix |
| **Major** | Hard to maintain or easy to break | Cognitive complexity > 15, duplicated logic, swallowed exception without a reason, new magic numbers | Fix before done |
| **Minor / Info** | Style and polish | Naming, comment wording, small simplifications | Fix if cheap |

## Reliability (bugs)

- **No blocking on async work** [S4462]: never `.Result`, `.Wait()`,
  `.GetAwaiter().GetResult()` or `Thread.Sleep` on the UI thread. Use `async`/`await`.
- **`async void` only for event handlers** [S3168]. Async commands and event handlers
  catch their own exceptions (an exception in `async void` crashes the app).
- **Dispose what you create** [S2930, S3881]: processes, `CancellationTokenSource`,
  timers, streams, `HttpResponseMessage`. Classes that own them implement `IDisposable`
  correctly; event subscriptions to longer-lived objects are removed.
- **Null safety** [S2259]: nullable reference types are on — don't silence them with
  `!` unless a comment says why the value can't be null.
- **No always-true/false conditions or dead branches** [S2583, S1854].
- **Process handling:** every started process has a timeout and is killed with its
  tree on cancel or timeout; read stdout and stderr asynchronously (a full pipe
  deadlocks the child).
- **Saved data:** write files atomically (temp file + replace); tolerate missing,
  old-format and corrupt files (keep a backup, load defaults, tell the user).
- **WPF:** bindings to read-only properties use `Mode=OneWay`; touch UI objects only on
  the dispatcher; `ObservableCollection` changes only on the UI thread.

## Security (vulnerabilities and hotspots)

The app runs **elevated** and executes shell commands, so these are Blocker/Critical:

- **Command injection** [S2076]: never build a command line from user or file data
  without validation or quoting (see `IsSafeSshToken`, `FlowCommands`). Prefer
  argument lists and `-EncodedCommand` for PowerShell.
- **OS command lookup** [S4036]: start system tools by absolute path
  (`Environment.SystemDirectory`), set `WorkingDirectory` to a known folder, and don't
  let cmd search the current folder (`NoDefaultCurrentDirectoryInExePath=1`).
- **Secrets** [S2068]: no credentials in code or committed files; secrets at rest are
  DPAPI-encrypted (`SecretProtector`, `SecretJsonProtector`); never log input, output,
  keys, tokens, passwords, headers or request bodies.
- **TLS** [S4830, S5332]: never disable certificate validation; use `https://` for
  every network call and every link opened with `Process.Start`.
- **Regular expressions on untrusted input** [S6444]: avoid nested quantifiers; add a
  match timeout when the input can be large or hostile. (Existing Core patterns run on
  local process output and have no nested quantifiers.)
- **Deserialization:** `System.Text.Json` / Newtonsoft without type-name handling only
  (`TypeNameHandling.None`).
- **Files and registry:** write only under `%AppData%\NexusShell`, a path the user
  chose, or the documented registry keys (Explorer context menu, file handler, run at
  startup), and only as the user's settings say. Never add a registry write that the
  user can't turn off.

## Maintainability (code smells)

- **Cognitive complexity ≤ 15 per method** [S3776]: extract well-named helpers.
- **Parameters ≤ 7** [S107]; group related values in a record.
- **No unused code** [S1144 private members, S1481 locals, S1172 parameters], **no
  commented-out code** [S125], **no `TODO` left behind** [S1135] — open an issue instead.
- **No empty blocks** [S108] and **don't ignore generic exceptions** [S2486]. A
  best-effort catch (sound, announcements, visual effects, cleanup) catches the
  narrowest type it can and says why in a comment.
- **Log or rethrow, not both** [S2139]; **don't throw `Exception`/`SystemException`**
  [S112] — use a specific or domain exception (`AIServiceException`).
- **No duplicated literals** used 3+ times [S1192] — make a constant.
- **Logging templates** must be constant [CA2254]: `_logger.LogInformation("Saved {Count} flows", n)`.
- **Make methods static** when they use no instance state [S2325]; no nested ternaries [S3358].
- **Naming:** PascalCase types/members, `_camelCase` private fields, `Async` suffix on
  async methods, interfaces start with `I`.
- **Put logic where it can be tested:** no business logic in code-behind; logic that
  needs no UI goes in `NexusShell.Core`.
- **Comments say why**, not what. Public members of Core types get `<summary>` docs.

## Accessibility (blocking for this app)

See [accessibility-and-sound](features/accessibility-and-sound.md). In short: every
control has an accessible name and works from the keyboard with visible focus; status
is announced once through a live region; nothing relies on colour or sound alone;
contrast ≥ 4.5:1.

## Performance and responsiveness

- The UI thread does no I/O, no process waits, no network and no large string work.
- Terminal output is streamed and capped; never accumulate unbounded strings or lists.
- Throttle frequent UI updates (progress ≤ ~3 per second; sounds have minimum gaps).
- Cache expensive probes (see `FlowRunner`'s detection cache) and invalidate them
  when state changes.

## Dependencies

No new runtime packages (`NexusShell.App`, `NexusShell.Core`); the App lock file never
changes. Test-only packages may be added to `NexusShell.Tests` with the maintainer's
agreement. Analyzers such as `SonarAnalyzer.CSharp` are not added as packages for the
same reason — analysis runs in CI instead ([sonarqube.md](sonarqube.md)).
