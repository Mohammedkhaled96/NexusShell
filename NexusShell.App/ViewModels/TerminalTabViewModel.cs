using Microsoft.Extensions.Logging;
using NexusShell.App.Commands;
using NexusShell.App.Interfaces;
using NexusShell.App.Models;
using NexusShell.App.Services;
using NexusShell.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Documents; // Added for FlowDocument

namespace NexusShell.App.ViewModels
{
    public class TerminalTabViewModel : ViewModelBase, IDisposable
    {
        private readonly ITerminalSession _terminal;
        private readonly ICommandHistory _history;
        // This tab's Up / Down position in the shared history, and its unsent draft.
        private readonly CommandHistoryBrowser _historyBrowser;
        private readonly ILogger _logger;
        private readonly IConfigManager _configManager;
        private readonly IAIService _aiService;
        private readonly IWindowService _windowService; // New field
        private readonly INotificationService _notificationService;
        private readonly ISoundService _soundService;
        private readonly IInteractiveScreenService _interactiveScreenService;
        public IInteractiveScreenService InteractiveScreenService => _interactiveScreenService;
        private readonly ShellProfile _profile;

        /// <summary>The shell profile this tab's session runs (PowerShell, CMD, WSL...).</summary>
        public ShellProfile Profile => _profile;
        private readonly string? _workingDirectory;

        // ── Command-completion notification (long-running command done while window unfocused) ──
        private static readonly TimeSpan NotifyThreshold = TimeSpan.FromSeconds(5);
        private DateTime _commandStartUtc;
        private string   _runningCommandLabel = string.Empty;

        // ── Idle-watchdog completion detection ──────────────────────────────────
        // The in-stream prompt regex can miss a completion (prompt split across read
        // chunks, ANSI cursor redraws, or the noise filter deduping a repeated
        // prompt), leaving the Run/Stop toggle stuck on "Stop". This watchdog is the
        // robust fallback: it taps the RAW terminal tail (which the filter pipeline
        // can't alter) and, once output has settled, completes ONLY if that tail ends
        // at a real shell prompt — so a genuinely-running silent command is never
        // falsely marked complete.
        private const int RawTailCap          = 512;  // chars of raw tail kept for prompt scan
        private const int IdleCheckIntervalMs = 350;  // how often the watchdog ticks while running
        private const int IdleQuietMs         = 700;  // output must be silent this long before completing
        private readonly DispatcherTimer _idleTimer;
        private readonly System.Text.StringBuilder _rawTail = new System.Text.StringBuilder(RawTailCap + 64);
        private readonly object _rawTailLock = new object();
        private long _lastOutputTicks;

        // Prompt recognition (LooksLikePrompt / StripForPromptScan) lives in
        // NexusShell.Core.PromptScan, where it is covered by unit tests.

        public string Header { get; set; }

        public event Action? ClearScreenRequested;
        public event Action? RefreshRequested;

        /// <summary>
        /// Raw, UNFILTERED ConPTY output, forwarded to the WebView output renderer
        /// where a hidden xterm.js resolves it into clean text (no C# filter pipeline).
        /// </summary>
        public event Action<string>? RawOutputReceived;

        /// <summary>
        /// Fired when the user submits a command, so the renderer opens a new
        /// accessible command-block labelled with the command text (v4.0.0 model).
        /// </summary>
        public event Action<string>? CommandStarted;

        /// <summary>
        /// Fired when the active command finishes execution (prompt returned).
        /// </summary>
        public event Action? CommandCompleted;

        private string _currentCommand = string.Empty;
        public string CurrentCommand
        {
            get => _currentCommand;
            set => SetProperty(ref _currentCommand, value);
        }

        /// <summary>
        /// Asks the view that renders this tab's output to do something only the
        /// renderer can (open its Find bar, copy the latest output, move between
        /// command blocks). Raised on the UI thread.
        /// </summary>
        public event Action<RendererAction>? RendererActionRequested;

        public void RequestRendererAction(RendererAction action) => RendererActionRequested?.Invoke(action);

        private bool _isFirstCommand = true;

        // Detects a Windows/PowerShell/CMD prompt at the end of a chunk,
        // e.g. "PS C:\Users\mo> " or "C:\Windows\System32> " or wrapped multi-line prompt.
        // Used directly by the fast-path completion check; the pattern itself is
        // defined once, in PromptScan, so the two can never drift apart.
        private static readonly Regex _promptDetect = PromptScan.PromptDetect;

        private bool _isCommandRunning;
        /// <summary>True while a command is executing; false when idle at a shell prompt.</summary>
        public bool IsCommandRunning
        {
            get => _isCommandRunning;
            private set => SetProperty(ref _isCommandRunning, value);
        }

        public ICommand SendCommand { get; }
        public ICommand CloseTabCommand { get; }
        public ICommand PreviousCommand { get; }
        public ICommand NextCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand RefreshCommand { get; }
        public ICommand ExplainAllOutputCommand { get; }
        public ICommand ExplainLatestOutputCommand { get; }
        public ICommand SummarizeAllOutputCommand { get; }
        public ICommand SummarizeLatestOutputCommand { get; }
        public ICommand CleanAllOutputCommand { get; }
        public ICommand CleanLatestOutputCommand { get; }
        public ICommand ChatAboutAllOutputCommand    { get; }
        public ICommand ChatAboutLatestOutputCommand { get; }
        public ICommand OpenSearchCommand { get; }

        public event Action<TerminalTabViewModel>? CloseRequested;

        // Persist output history to survive View recreation (e.g., Tab switching or Sleep/Wake).
        // _outputHistory holds ANSI-STRIPPED text (consumed by the AI explain/summarize features);
        // _rawHistory holds the RAW VT stream, replayed into a freshly-created WebView renderer.
        private readonly System.Text.StringBuilder _outputHistory = new System.Text.StringBuilder();
        private readonly System.Text.StringBuilder _rawHistory = new System.Text.StringBuilder();
        private const int RawHistoryMaxBytes    = 4 * 1024 * 1024; // 4 MB rolling cap
        private const int RawHistoryTrimPercent = 20;

        public TerminalTabViewModel(
            string header,
            ShellProfile profile,
            ITerminalSession terminal,
            ICommandHistory history,
            ILogger logger,
            IConfigManager configManager,
            IAIService aiService,
            IWindowService windowService,
            INotificationService notificationService,
            ISoundService soundService,
            IInteractiveScreenService interactiveScreenService,
            string? workingDirectory = null)
        {
            Header = header;
            _profile = profile;
            _workingDirectory = workingDirectory;
            _terminal = terminal;
            _history = history;
            _historyBrowser = new CommandHistoryBrowser(history.GetAll());
            _logger = logger;
            _configManager = configManager;
            _aiService = aiService;
            _windowService = windowService;
            _notificationService = notificationService;
            _soundService = soundService;
            _interactiveScreenService = interactiveScreenService;

            // Interactive prompts are detected in the renderer (WebTerminal/terminal.html)
            // and arrive through HandleJsPromptDetected.

            SendCommand = new RelayCommand(ExecuteSendCommand);
            CloseTabCommand = new RelayCommand(_ => CloseRequested?.Invoke(this));
            // Null means there is no command that way: the box keeps what it has, so Down
            // on an unsent draft never clears it (see CommandHistoryBrowser).
            PreviousCommand = new RelayCommand(_ => CurrentCommand = _historyBrowser.Previous(CurrentCommand) ?? CurrentCommand);
            NextCommand = new RelayCommand(_ => CurrentCommand = _historyBrowser.Next(CurrentCommand) ?? CurrentCommand);
            StopCommand = new RelayCommand(_ => StopCurrentExecution());
            RefreshCommand = new RelayCommand(_ => 
            {
                // 1. Flush the backend (ConPTY)
                _terminal.Refresh();
                // 2. Refresh the UI (AvalonEdit)
                RefreshRequested?.Invoke();
            });
            ExplainAllOutputCommand    = new RelayCommand(async (_) => await ExecuteExplainOutput(all: true));
            ExplainLatestOutputCommand = new RelayCommand(async (_) => await ExecuteExplainOutput(all: false));
            SummarizeAllOutputCommand    = new RelayCommand(async (_) => await ExecuteSummarizeOutput(all: true));
            SummarizeLatestOutputCommand = new RelayCommand(async (_) => await ExecuteSummarizeOutput(all: false));
            CleanAllOutputCommand    = new RelayCommand(async (_) => await ExecuteCleanOutput(all: true));
            CleanLatestOutputCommand = new RelayCommand(async (_) => await ExecuteCleanOutput(all: false));
            ChatAboutAllOutputCommand    = new RelayCommand(_ => ExecuteChatAboutOutput(all: true));
            ChatAboutLatestOutputCommand = new RelayCommand(_ => ExecuteChatAboutOutput(all: false));
            OpenSearchCommand = new RelayCommand(_ => RequestRendererAction(RendererAction.Find));

            _terminal.OutputReceived += OnTerminalOutput;

            // Idle-watchdog timer (UI thread). Runs only while a command executes.
            _idleTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(IdleCheckIntervalMs),
                DispatcherPriority.Background,
                IdleTimer_Tick,
                Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher);
            _idleTimer.Stop(); // the 4-arg ctor starts immediately; idle until a command runs

            // Start in background to prevent UI freeze and handle timing via Smart Wait
            Task.Run(() => InitializeShell(_profile, _workingDirectory));
        }

        // Latest output = last 3000 characters of the output buffer
        private const int LatestOutputCharLimit    = 3000;
        private const int OutputHistoryMaxBytes    = 5 * 1024 * 1024; // 5 MB rolling cap
        private const int OutputHistoryTrimPercent = 20;               // drop oldest 20 % when cap hit
        private const int ShellReadyMaxRetries     = 30;
        private const int ShellReadyRetryDelayMs   = 100;

        private async Task ExecuteExplainOutput(bool all)
        {
            string output;
            lock (_outputHistory)
            {
                output = _outputHistory.ToString();
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                _windowService.ShowAIResponseWindow("Explain Output", "No output available to analyze.");
                return;
            }

            string label;
            if (all)
            {
                label = "Explain All Output";
            }
            else
            {
                label = "Explain Latest Output";
                if (output.Length > LatestOutputCharLimit)
                    output = output.Substring(output.Length - LatestOutputCharLimit);
            }

            AIAudioPlayer.Play();
            try
            {
                var explanation = await _aiService.ExplainOutputAsync(output);
                _windowService.ShowAIResponseWindow(label, explanation);
            }
            finally
            {
                AIAudioPlayer.Stop();
            }
        }

        private async Task ExecuteSummarizeOutput(bool all)
        {
            string output;
            lock (_outputHistory)
            {
                output = _outputHistory.ToString();
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                _windowService.ShowAIResponseWindow("Summarize Output", "No output available to summarize.");
                return;
            }

            string label;
            if (all)
            {
                label = "Summarize All Output";
            }
            else
            {
                label = "Summarize Latest Output";
                if (output.Length > LatestOutputCharLimit)
                    output = output.Substring(output.Length - LatestOutputCharLimit);
            }

            AIAudioPlayer.Play();
            try
            {
                var summary = await _aiService.SummarizeOutputAsync(output);
                _windowService.ShowAIResponseWindow(label, summary);
            }
            finally
            {
                AIAudioPlayer.Stop();
            }
        }

        private async Task ExecuteCleanOutput(bool all)
        {
            string output;
            lock (_outputHistory)
            {
                output = _outputHistory.ToString();
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                _windowService.ShowAIResponseWindow("Clean Output", "No output available to clean.");
                return;
            }

            string label;
            if (all)
            {
                label = "Clean All Output";
            }
            else
            {
                label = "Clean Latest Output";
                if (output.Length > LatestOutputCharLimit)
                    output = output.Substring(output.Length - LatestOutputCharLimit);
            }

            var cleaned = await _aiService.CleanOutputAsync(output, all);
            _windowService.ShowAIResponseWindow(label, cleaned);
        }

        private void ExecuteChatAboutOutput(bool all)
        {
            string output;
            lock (_outputHistory)
            {
                output = _outputHistory.ToString();
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                _windowService.ShowAIResponseWindow("Chat About Output", "No output available to chat about.");
                return;
            }

            string label;
            if (all)
            {
                label = "All Terminal Output";
            }
            else
            {
                label = "Latest Terminal Output";
                if (output.Length > LatestOutputCharLimit)
                    output = output.Substring(output.Length - LatestOutputCharLimit);
            }

            _windowService.ShowAIChatWindow(output, label);
        }

        public string GetHistory()
        {
            lock (_outputHistory)
            {
                return _outputHistory.ToString();
            }
        }

        /// <summary>Raw VT scrollback snapshot, replayed when the WebView renderer is (re)created.</summary>
        public string GetRawHistory()
        {
            lock (_rawHistory)
            {
                return _rawHistory.ToString();
            }
        }

        private void InitializeShell(ShellProfile profile, string? workingDirectory)
        {
            try
            {
                // SMART WAIT LOOP:
                // Wait until the View has subscribed to the TextReceived event.
                // This guarantees that the UI is ready to display output before we start the shell.
                // We timeout after 3 seconds to avoid blocking indefinitely.
                // Wait until the WebView output renderer has subscribed so the shell's
                // startup banner is captured (not raced away before the page is ready).
                int maxRetries = ShellReadyMaxRetries;
                while (RawOutputReceived == null && maxRetries > 0)
                {
                    System.Threading.Thread.Sleep(ShellReadyRetryDelayMs);
                    maxRetries--;
                }

                var settings = _configManager.Load();
                string args = profile.Arguments;

                // Dynamic Argument Handling based on Settings
                // Ensures header visibility based on user preference, overriding -NoLogo if needed.
                if (settings.ShowShellHeader)
                {
                    // If user wants header, remove -NoLogo so PowerShell displays it
                    args = args.Replace("-NoLogo", "", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    // If user wants clean screen, ensure -NoLogo is present
                    if (!args.Contains("-NoLogo", StringComparison.OrdinalIgnoreCase) && 
                        profile.Command.Contains("powershell", StringComparison.OrdinalIgnoreCase))
                    {
                        args = "-NoLogo " + args;
                    }
                }

                string command = profile.Command;
                if (command.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase) || 
                    command.Equals("powershell", StringComparison.OrdinalIgnoreCase))
                {
                    // Resolve to full path to avoid potential 0xc0000142 or path issues
                    string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
                    string fullPath = Path.Combine(systemRoot, @"System32\WindowsPowerShell\v1.0\powershell.exe");
                    if (File.Exists(fullPath)) command = fullPath;
                }

                string? actualWorkingDirectory = workingDirectory;
                if (!string.IsNullOrEmpty(workingDirectory) && Directory.Exists(workingDirectory))
                {
                    bool hasDlls = false;
                    try
                    {
                        hasDlls = Directory.EnumerateFiles(workingDirectory, "*.dll").Any();
                    }
                    catch { }

                    if (hasDlls)
                    {
                        // Safe startup to prevent 0xc0000142 DLL initialization failure.
                        // Start the process in the system directory, and navigate to the target directory via startup arguments.
                        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
                        actualWorkingDirectory = Path.Combine(systemRoot, "System32");

                        if (command.Contains("powershell", StringComparison.OrdinalIgnoreCase))
                        {
                            string escapedPath = workingDirectory.Replace("'", "''");
                            args += $" -NoExit -Command \"Set-Location -LiteralPath '{escapedPath}'\"";
                        }
                        else if (command.Contains("cmd.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            args = PromptScan.GetModifiedArgsForCmd(args, workingDirectory);
                        }
                        else if (command.Contains("wsl.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            args += $" --cd \"{workingDirectory}\"";
                        }
                    }
                }

                string cmd = $"\"{command}\" {args}";
                _terminal.Start(cmd, actualWorkingDirectory);

                // Auto-Clean Logic (Clean Screen) - REMOVED
                // The previous logic waited 1.5s and then cleared the screen to hide "startup noise".
                // However, this caused a race condition where valid user output (if executed quickly)
                // was wiped out unexpectedly. 
                // We now rely solely on command-line arguments (like -NoLogo) to handle startup cleanliness.
                /*
                if (!settings.ShowShellHeader)
                {
                    // ... removed ...
                }
                */
            }
            catch (Exception ex)
            {
                _soundService.Play(AppSound.Error);
                RawOutputReceived?.Invoke($"\r\n[ERROR] Failed to start shell: {ex.Message}\r\n");
            }
        }

        private void MaybeNotifyCommandCompleted(string command, TimeSpan elapsed)
        {
            if (elapsed < NotifyThreshold)               return;
            if (string.IsNullOrWhiteSpace(command))      return;
            if (Application.Current?.MainWindow is { } mw && mw.IsActive) return; // user is watching
            _notificationService.NotifyCommandCompleted(command, elapsed);
        }

        /// <summary>
        /// Raw ConPTY output tap (reader thread). Forwards the RAW stream to the WebView
        /// output renderer (the hidden xterm.js resolves it to clean text — no C# filter
        /// pipeline), then maintains the ANSI-stripped bookkeeping the rest of the app
        /// still relies on: AI history, sound, prompt-completion and the idle-watchdog
        /// raw tail. (Interactive prompts are detected in the renderer.)
        /// </summary>
        private void OnTerminalOutput(string data)
        {
            if (string.IsNullOrEmpty(data)) return;

            // 1) Drive the display with the RAW, unfiltered stream → clean output, no dup.
            RawOutputReceived?.Invoke(data);
            lock (_rawHistory)
            {
                _rawHistory.Append(data);
                if (_rawHistory.Length > RawHistoryMaxBytes)
                    _rawHistory.Remove(0, _rawHistory.Length * RawHistoryTrimPercent / 100);
            }

            Interlocked.Exchange(ref _lastOutputTicks, Environment.TickCount64);

            string stripped = PromptScan.StripForPromptScan(data);
            if (stripped.Length == 0) return;

            // 2) Idle-watchdog raw tail (prompt recognition once output settles).
            lock (_rawTailLock)
            {
                _rawTail.Append(stripped);
                if (_rawTail.Length > RawTailCap)
                    _rawTail.Remove(0, _rawTail.Length - RawTailCap);
            }

            // 3) AI explain/summarize history (clean text).
            lock (_outputHistory)
            {
                _outputHistory.Append(stripped);
                if (_outputHistory.Length > OutputHistoryMaxBytes)
                    _outputHistory.Remove(0, _outputHistory.Length * OutputHistoryTrimPercent / 100);
            }

            // 4) Fast-path completion: a bare shell prompt means the command finished.
            if (_isCommandRunning && !_terminal.HasChildProcesses(_childrenAtCommandStart))
            {
                string tail;
                lock (_rawTailLock) { tail = _rawTail.ToString(); }
                if (_promptDetect.IsMatch(stripped) || PromptScan.LooksLikePrompt(tail))
                    Application.Current?.Dispatcher.BeginInvoke(() => MarkCommandCompleted());
            }

            // 5) Output tick (throttled in the service).
            _soundService.Play(AppSound.Output);
        }

        /// <summary>
        /// Fires on the UI thread while a command runs. Once output has been silent
        /// for <see cref="IdleQuietMs"/> and the raw tail ends at a shell prompt, the
        /// command is considered complete. Requiring a prompt keeps a silent
        /// long-running command (e.g. Start-Sleep) correctly marked as running.
        /// </summary>
        private void IdleTimer_Tick(object? sender, EventArgs e)
        {
            if (!_isCommandRunning) { _idleTimer.Stop(); return; }
            if (Environment.TickCount64 - Interlocked.Read(ref _lastOutputTicks) < IdleQuietMs) return;

            // If a child process (like agy, python, node, etc.) is running, keep command active
            if (_terminal.HasChildProcesses(_childrenAtCommandStart)) return;

            string tail;
            lock (_rawTailLock) { tail = _rawTail.ToString(); }
            if (PromptScan.LooksLikePrompt(tail))
                MarkCommandCompleted();
        }

        /// <summary>
        /// Single completion path (fast-path prompt detection AND idle watchdog route
        /// here). Idempotent: the first caller flips state, stops the watchdog and
        /// plays the completion cue; later callers no-op, so there is no double sound.
        /// MUST run on the UI thread.
        /// </summary>
        private void MarkCommandCompleted()
        {
            if (!_isCommandRunning) return;

            var elapsed = DateTime.UtcNow - _commandStartUtc;
            var label   = _runningCommandLabel;

            IsCommandRunning = false;
            _idleTimer.Stop();
            _soundService.Play(AppSound.CommandCompleted);
            MaybeNotifyCommandCompleted(label, elapsed);
            CommandCompleted?.Invoke();
        }

        private void ExecuteSendCommand(object? obj)
        {
            if (string.IsNullOrWhiteSpace(CurrentCommand)) return;

            _soundService.Play(AppSound.CommandSent);

            var command = CurrentCommand.Trim();
            
            // Apply Aliases
            var settings = _configManager.Load();
            var alias = settings.Aliases.Find(a => a.Trigger.Equals(command, StringComparison.OrdinalIgnoreCase));
            if (alias != null)
            {
                command = alias.Command;
            }

            CurrentCommand = string.Empty;

            _history.Add(command);
            _historyBrowser.Reset();

            if (command.Equals("cls", StringComparison.OrdinalIgnoreCase) || command.Equals("clear", StringComparison.OrdinalIgnoreCase))
            {
                lock (_rawHistory) { _rawHistory.Clear(); }
                ClearScreenRequested?.Invoke();
            }
            else
            {
                BeginCommand(CommandLabel.For(command), command);
            }
        }

        /// <summary>
        /// Runs a script's text in the shell as one command block labelled
        /// <paramref name="label"/> (File &gt; Open Script, or a script passed on the
        /// command line). Returns false, sending nothing, while another command runs:
        /// the text would otherwise go to that program's input.
        /// </summary>
        public bool RunScript(string scriptContent, string label)
        {
            if (IsCommandRunning || string.IsNullOrWhiteSpace(scriptContent)) return false;
            _soundService.Play(AppSound.CommandSent);
            BeginCommand(label, scriptContent.TrimEnd('\r', '\n'));
            return true;
        }

        // Children the shell already had when the running command started (see
        // ITerminalSession.GetChildProcessIds). Replaced as a whole; read by the reader thread.
        private volatile IReadOnlySet<int> _childrenAtCommandStart = new HashSet<int>();

        private void BeginCommand(string label, string input)
        {
            _commandStartUtc     = DateTime.UtcNow;
            _runningCommandLabel = label;
            _childrenAtCommandStart = _terminal.GetChildProcessIds();
            IsCommandRunning     = true;

            // Open a new accessible command-block in the renderer, labelled with the command.
            CommandStarted?.Invoke(label);

            // Arm the idle watchdog for this command. Clear the previous prompt
            // from the raw tail so a stale prompt can't trigger instant completion.
            lock (_rawTailLock) { _rawTail.Clear(); }
            Interlocked.Exchange(ref _lastOutputTicks, Environment.TickCount64);
            _idleTimer.Start();

            // VISUAL SEPARATION FOR INPUT
            if (_isFirstCommand)
            {
                _terminal.WriteInput("\r\n" + input);
                _isFirstCommand = false;
            }
            else
            {
                _terminal.WriteInput(input);
            }
        }

        // Last grid size applied to this tab's console (0 = none yet).
        private int _lastColumns;
        private int _lastRows;

        /// <summary>
        /// Resizes this tab's pseudo console to the grid the renderer measured for the
        /// visible output area. Non-positive sizes and repeats of the last size are ignored.
        /// TerminalSession also keeps the last size, so a shell that starts (or restarts)
        /// after this call begins at this size rather than the 120x30 fallback.
        /// </summary>
        public void Resize(int columns, int rows)
        {
            if (columns <= 0 || rows <= 0) return;
            if (columns == _lastColumns && rows == _lastRows) return;
            _lastColumns = columns;
            _lastRows = rows;
            _terminal.Resize(columns, rows);
        }

        public void WriteInput(string input) => _terminal.WriteInput(input);

        /// <summary>
        /// Sends raw bytes directly to the ConPTY child process stdin without adding \r\n.
        /// </summary>
        public void SendRawInput(byte[] data) => _terminal.WriteRawInput(data);

        /// <summary>
        /// Sends a single UTF-8 character directly to the ConPTY stdin.
        /// </summary>
        public void SendCharacter(char c) => _terminal.WriteRawInput(Encoding.UTF8.GetBytes(new[] { c }));

        /// <summary>
        /// Sends a raw string directly to ConPTY stdin without delay.
        /// </summary>
        public void SendRawString(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            _terminal.WriteRawInput(Encoding.UTF8.GetBytes(s));
        }
        
        public void StopCurrentExecution()
        {
            // Send Ctrl+C to interrupt the current process
            _terminal.WriteInput("\x03");

            // Cue completion only if a command was actually running. We clear the
            // flag BEFORE the shell prints its next prompt, so OnTextReceived won't
            // double-fire CommandCompleted — this is the single completion cue for a
            // manual stop. (A bare Ctrl+C at an idle prompt stays silent.)
            bool wasRunning = IsCommandRunning;
            IsCommandRunning = false;
            _idleTimer.Stop();
            if (wasRunning)
                _soundService.Play(AppSound.CommandCompleted);
        }

        public void Clear()
        {
            lock (_outputHistory)
            {
                _outputHistory.Clear();
            }
            lock (_rawHistory)
            {
                _rawHistory.Clear();
            }
            ClearScreenRequested?.Invoke();
        }
        // ── Interactive-prompt detection handler ──────────────────────────

        /// <summary>
        /// Called by <see cref="HandleJsPromptDetected"/> when the renderer
        /// (WebTerminal/terminal.html) identifies an interactive prompt in the terminal
        /// output. Marshals to the UI thread, shows the Interactive Screen overlay, and
        /// sends the user's choice back to ConPTY stdin.
        /// </summary>
        private void OnPromptDetected(DetectedPrompt prompt)
        {
            // Type and option count only: the title and options are terminal content
            // and must not reach the log file.
            _logger.LogDebug("Interactive prompt detected: {PromptType} with {OptionCount} option(s).",
                prompt.Type, prompt.Options.Count);
            Application.Current?.Dispatcher.BeginInvoke(new Action(async () =>
            {
                // Only show when a command is still running (process is blocked on stdin).
                // If the shell prompt has already appeared, skip.
                if (!_isCommandRunning)
                    return;

                try
                {
                    var config = BuildConfigFromPrompt(prompt);
                    var result = await _interactiveScreenService.ShowAsync(config);

                    if (!result.WasCancelled)
                    {
                        if (prompt.Type == PromptType.TuiSelector)
                        {
                            if (result.SelectedOption?.Tag is string tagStr && int.TryParse(tagStr, out int targetIdx))
                            {
                                int currentIdx = prompt.CurrentIndex;
                                int diff = targetIdx - currentIdx;
                                if (diff > 0)
                                {
                                    // Send 'diff' Down arrows
                                    for (int i = 0; i < diff; i++)
                                    {
                                        _terminal.WriteRawInput(new byte[] { 0x1B, 0x5B, 0x42 }); // Down
                                        await Task.Delay(20);
                                    }
                                }
                                else if (diff < 0)
                                {
                                    // Send '-diff' Up arrows
                                    for (int i = 0; i < -diff; i++)
                                    {
                                        _terminal.WriteRawInput(new byte[] { 0x1B, 0x5B, 0x41 }); // Up
                                        await Task.Delay(20);
                                    }
                                }

                                // Send Enter
                                _terminal.WriteRawInput(new byte[] { 0x0D }); // Enter
                            }
                        }
                        else if (result.SelectedOption?.Tag is string responseValue)
                        {
                            _terminal.WriteInput(responseValue);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Interactive prompt overlay failed");
                }
            }));
        }

        /// <summary>
        /// Translates a <see cref="DetectedPrompt"/> into an
        /// <see cref="InteractiveScreenConfig"/> ready for the overlay service.
        /// </summary>
        private InteractiveScreenConfig BuildConfigFromPrompt(DetectedPrompt prompt)
        {
            var options = prompt.Options.Select(o => new InteractiveOption
            {
                Text        = o.DisplayText,
                ShortcutKey = prompt.Type == PromptType.TuiSelector ? string.Empty : o.Value,
                IsEnabled   = true,
                Tag         = o.Value   // value sent back to ConPTY
            }).ToList();

            string description = prompt.Type switch
            {
                PromptType.NumberedList
                    => "Use arrow keys to navigate, press a number/letter to jump, Enter to confirm.",
                PromptType.YesNo
                    => "Press Y for Yes, N for No, or use the arrow keys.",
                PromptType.TuiSelector
                    => "Use arrow keys to navigate, Enter to select, or press shortcuts shown.",
                _ => "Select an option."
            };

            Func<Key, string, bool>? keyPressedHandler = null;

            if (prompt.Type == PromptType.TuiSelector)
            {
                keyPressedHandler = (key, keyStr) =>
                {
                    var rawBytes = GetRawBytesForTuiKey(key, keyStr);
                    if (rawBytes != null)
                    {
                        // Send the bytes to the terminal session immediately
                        _terminal.WriteRawInput(rawBytes);

                        // If it was a navigation key, return false so the default WPF ListBox
                        // navigation runs (updates SelectedIndex and moves selection in the UI).
                        bool isNavigation = key == Key.Up || key == Key.Down || key == Key.Left || key == Key.Right;
                        if (isNavigation)
                        {
                            return false;
                        }

                        // For non-navigation keys (Enter, Esc, Tab, ?, etc.), we dismiss the overlay
                        // and return true to consume the key.
                        _interactiveScreenService.Dismiss();
                        return true;
                    }
                    return false;
                };
            }

            return new InteractiveScreenConfig
            {
                Title                = prompt.Title,
                Description          = description,
                PlatformName         = Header,           // tab name
                Options              = options,
                AllowCancel          = true,
                ConfirmText          = "Confirm  [Enter]",
                CancelText           = "Cancel  [Esc]",
                InitialSelectedIndex = prompt.Type == PromptType.TuiSelector ? prompt.CurrentIndex : 0,
                KeyPressedHandler    = keyPressedHandler
            };
        }

        /// <summary>
        /// Translates a WPF key and its string representation into ANSI/ASCII bytes for TUI applications.
        /// </summary>
        private static byte[]? GetRawBytesForTuiKey(Key key, string keyString)
        {
            switch (key)
            {
                case Key.Up:
                    return new byte[] { 0x1B, 0x5B, 0x41 }; // ESC [ A
                case Key.Down:
                    return new byte[] { 0x1B, 0x5B, 0x42 }; // ESC [ B
                case Key.Right:
                    return new byte[] { 0x1B, 0x5B, 0x43 }; // ESC [ C
                case Key.Left:
                    return new byte[] { 0x1B, 0x5B, 0x44 };  // ESC [ D
                case Key.Enter:
                    return new byte[] { 0x0D };             // Carriage Return (\r)
                case Key.Escape:
                    return new byte[] { 0x1B };             // ESC
                case Key.Tab:
                    return new byte[] { 0x09 };             // Tab
                case Key.Space:
                    return new byte[] { 0x20 };             // Space
                case Key.Back:
                    return new byte[] { 0x08 };             // Backspace
            }

            if (key >= Key.D0 && key <= Key.D9)
            {
                return new byte[] { (byte)('0' + (key - Key.D0)) };
            }
            if (key >= Key.NumPad0 && key <= Key.NumPad9)
            {
                return new byte[] { (byte)('0' + (key - Key.NumPad0)) };
            }

            if (key >= Key.A && key <= Key.Z)
            {
                bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                char baseChar = isShiftDown ? 'A' : 'a';
                return new byte[] { (byte)(baseChar + (key - Key.A)) };
            }

            switch (key)
            {
                case Key.OemQuestion:
                    {
                        bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                        return new byte[] { (byte)(isShiftDown ? '?' : '/') };
                    }
                case Key.OemPlus:
                    {
                        bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                        return new byte[] { (byte)(isShiftDown ? '+' : '=') };
                    }
                case Key.OemMinus:
                    {
                        bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                        return new byte[] { (byte)(isShiftDown ? '_' : '-') };
                    }
                case Key.OemPeriod:
                    {
                        bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                        return new byte[] { (byte)(isShiftDown ? '>' : '.') };
                    }
                case Key.OemComma:
                    {
                        bool isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
                        return new byte[] { (byte)(isShiftDown ? '<' : ',') };
                    }
            }

            return null;
        }

        public void HandleJsPromptDetected(string json)
        {
            try
            {
                var dto = System.Text.Json.JsonSerializer.Deserialize<DetectedPromptDto>(json, new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (dto == null) return;

                var prompt = new DetectedPrompt
                {
                    Type = dto.Type == "yesno" ? PromptType.YesNo : (dto.Type == "tui" ? PromptType.TuiSelector : PromptType.NumberedList),
                    Title = dto.Title,
                    CurrentIndex = dto.CurrentIndex,
                    Options = dto.Options.Select(o => (o.Value, o.Text)).ToList()
                };

                OnPromptDetected(prompt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to parse JS prompt JSON");
            }
        }

        public void Dispose()
        {
            _idleTimer.Stop();
            _terminal.Dispose();
        }
    }

    public class DetectedPromptDto
    {
        public string Type { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public int CurrentIndex { get; set; }
        public List<OptionDto> Options { get; set; } = new();
    }

    public class OptionDto
    {
        public string Value { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }
}