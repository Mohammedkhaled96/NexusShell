using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using NexusShell.App.Commands;
using NexusShell.App.Interfaces;
using NexusShell.Core;

namespace NexusShell.App.ViewModels
{
    /// <summary>Whether a tool was found on this computer.</summary>
    public enum ToolInstallState { Unknown, Checking, Installed, NotInstalled }

    /// <summary>How a log line is coloured.</summary>
    public enum FlowLogKind { Normal, Heading, Output, Success, Failure, Skipped, Info, Warning }

    /// <summary>One line of the progress log.</summary>
    public sealed class FlowLogEntry
    {
        public FlowLogEntry(string text, FlowLogKind kind) { Text = text; Kind = kind; }
        public string Text { get; }
        public FlowLogKind Kind { get; }
        public override string ToString() => Text;
    }

    /// <summary>A runnable action (one flow) on a tool's card.</summary>
    public sealed class FlowActionItem : ViewModelBase
    {
        public FlowActionItem(Flow flow) { Flow = flow; }

        public Flow Flow { get; }
        public string Name => Flow.DisplayName;
        public string Description => Flow.Description;
        public string KindLabel => Flow.KindLabel;
        public FlowKind Kind => Flow.Kind;
        public bool IsRecommended => Flow.IsRecommended;
        public bool RequiresAdmin => Flow.RequiresAdmin;
        public bool RunsInTerminal => Flow.RunInTerminal;
        public bool IsUserFlow => !Flow.IsBuiltIn;

        public string RunLabel => Flow.RunInTerminal ? "Run in terminal" : "Run";
        public string RunAutomationName => Flow.RunInTerminal ? $"Run {Name} in the terminal" : $"Run {Name}";
        public string TerminalAutomationName => $"Type the commands for {Name} into the terminal";
        public string DeleteAutomationName => $"Delete {Name}";
        public string CommandsAutomationName => $"Commands for {Name}";

        /// <summary>Notes read by screen readers along with the name, e.g. "Recommended, needs administrator".</summary>
        public string Badges => string.Join(", ", new[]
        {
            IsRecommended ? "Recommended" : null,
            RequiresAdmin ? "Needs administrator" : null,
            RunsInTerminal ? "Runs in your terminal" : null,
            IsUserFlow ? "Your flow" : null,
        }.Where(s => s != null));

        private string _commandsPreview = "";
        public string CommandsPreview
        {
            get => _commandsPreview;
            private set => SetProperty(ref _commandsPreview, value);
        }

        private bool _canTypeInTerminal;
        /// <summary>True when the flow's commands can also be typed into the active terminal tab.</summary>
        public bool CanTypeInTerminal
        {
            get => _canTypeInTerminal;
            private set => SetProperty(ref _canTypeInTerminal, value);
        }

        public void UpdateForShell(ShellKind shell)
        {
            CommandsPreview = FlowCommands.Describe(Flow, shell);
            // Conditional steps ("only if installed with npm") need the background runner.
            CanTypeInTerminal = !Flow.RunInTerminal &&
                                Flow.Steps.All(s => string.IsNullOrWhiteSpace(s.RunIfCommand)) &&
                                FlowCommands.TerminalScript(Flow, shell) != null;
        }

        public override string ToString() => Name;
    }

    /// <summary>A tool in the list, with its install status and its actions.</summary>
    public sealed class FlowToolItem : ViewModelBase
    {
        public FlowToolItem(string name, string category, IEnumerable<Flow> flows)
        {
            Name = name;
            Category = category;
            Actions = flows.Select(f => new FlowActionItem(f)).ToList();

            // The tool's own description; for a hand-made tool with a single action, that action's.
            Description = Actions.Select(a => a.Flow.ToolDescription).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d))
                          ?? (Actions.Count == 1 ? Actions[0].Flow.Description : ActionCountText);
            Website = Actions.Select(a => a.Flow.Website).FirstOrDefault(IsWebLink);
            DetectCommand = Actions.Select(a => a.Flow.DetectCommand).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));

            SearchText = string.Join(" ", new[] { name, category, Description }
                .Concat(Actions.SelectMany(a => new[] { a.Name, a.Description }))).ToLowerInvariant();
        }

        public string Name { get; }
        public string Category { get; }
        public string Description { get; }
        public string? Website { get; }
        public bool HasWebsite => Website != null;
        public string? DetectCommand { get; }
        public bool CanDetect => DetectCommand != null;
        public IReadOnlyList<FlowActionItem> Actions { get; }
        public string SearchText { get; }
        public string ActionCountText => Actions.Count == 1 ? "1 action" : $"{Actions.Count} actions";

        private ToolInstallState _state;
        public ToolInstallState State
        {
            get => _state;
            set
            {
                if (SetProperty(ref _state, value))
                {
                    OnPropertyChanged(nameof(StatusText));
                    OnPropertyChanged(nameof(AccessibleName));
                }
            }
        }

        private string? _version;
        public string? Version
        {
            get => _version;
            private set
            {
                if (SetProperty(ref _version, value))
                {
                    OnPropertyChanged(nameof(StatusText));
                    OnPropertyChanged(nameof(AccessibleName));
                }
            }
        }

        public void Apply(ToolProbe probe)
        {
            Version = probe.IsPresent ? probe.Version : null;
            State = probe.IsPresent ? ToolInstallState.Installed : ToolInstallState.NotInstalled;
        }

        public string StatusText => State switch
        {
            ToolInstallState.Checking     => "Checking…",
            ToolInstallState.Installed    => Version != null ? $"Installed · {Version}" : "Installed",
            ToolInstallState.NotInstalled => "Not installed",
            _                             => ""
        };

        public string AccessibleName => State switch
        {
            ToolInstallState.Checking     => $"{Name}, checking",
            ToolInstallState.Installed    => Version != null ? $"{Name}, installed, version {Version}" : $"{Name}, installed",
            ToolInstallState.NotInstalled => $"{Name}, not installed",
            _                             => $"{Name}, {ActionCountText}"
        };

        public override string ToString() => AccessibleName;

        internal static bool IsWebLink(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }

    /// <summary>
    /// Drives the Flows manager: lists tools by category with their install status, runs a tool's
    /// actions in the background (or in the terminal for interactive ones), shows step progress and
    /// a log, and imports, exports and deletes the user's own flows.
    /// </summary>
    public class FlowsManagerViewModel : ViewModelBase, IDisposable
    {
        private const int MaxLogLines = 800;
        private const int MaxParallelChecks = 6;

        private readonly IFlowLibrary _library;
        private readonly IFlowRunner _runner;
        private readonly MainViewModel _mainViewModel;
        private readonly IDialogService _dialogService;
        private readonly DispatcherTimer _elapsedTimer;
        private readonly Stopwatch _elapsed = new();
        private CancellationTokenSource? _runCts;
        private CancellationTokenSource? _statusCts;
        private string? _topFlowName;
        private bool _disposed;

        public ObservableCollection<FlowToolItem> Tools { get; } = new();
        public ICollectionView ToolsView { get; }
        public ObservableCollection<FlowLogEntry> Log { get; } = new();

        /// <summary>Raised after an interactive flow was handed to the terminal, so the window can close.</summary>
        public event Action? CloseRequested;

        public ICommand RunFlowCommand { get; }
        public ICommand RunInTerminalCommand { get; }
        public ICommand CancelCommand { get; }
        public ICommand DeleteFlowCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand RefreshStatusCommand { get; }
        public ICommand CopyLogCommand { get; }
        public ICommand ClearLogCommand { get; }
        public ICommand OpenWebsiteCommand { get; }

        public FlowsManagerViewModel(IFlowLibrary library, IFlowRunner runner, MainViewModel mainViewModel, IDialogService dialogService)
        {
            _library = library;
            _runner = runner;
            _mainViewModel = mainViewModel;
            _dialogService = dialogService;

            ToolsView = CollectionViewSource.GetDefaultView(Tools);
            ToolsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FlowToolItem.Category)));
            ToolsView.Filter = MatchesSearch;

            _elapsedTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _elapsedTimer.Tick += (_, _) => ElapsedText = FormatElapsed(_elapsed.Elapsed);

            RunFlowCommand       = new RelayCommand(p => _ = RunFlowAsync(p as FlowActionItem), p => p is FlowActionItem && !IsRunning);
            RunInTerminalCommand = new RelayCommand(p => SendToTerminal(p as FlowActionItem), p => p is FlowActionItem);
            CancelCommand        = new RelayCommand(_ => _runCts?.Cancel(), _ => IsRunning);
            DeleteFlowCommand    = new RelayCommand(p => DeleteFlow(p as FlowActionItem), p => p is FlowActionItem { IsUserFlow: true } && !IsRunning);
            ImportCommand        = new RelayCommand(_ => ImportFlows(), _ => !IsRunning);
            ExportCommand        = new RelayCommand(_ => ExportFlows());
            RefreshStatusCommand = new RelayCommand(_ => _ = CheckStatusAsync(refresh: true, announce: true), _ => !IsCheckingStatus);
            CopyLogCommand       = new RelayCommand(_ => CopyLog(), _ => Log.Count > 0);
            ClearLogCommand      = new RelayCommand(_ => Log.Clear(), _ => Log.Count > 0 && !IsRunning);
            OpenWebsiteCommand   = new RelayCommand(_ => OpenWebsite(), _ => SelectedTool?.HasWebsite == true);

            BuildTools();
            SelectedTool = ToolsView.Cast<FlowToolItem>().FirstOrDefault();
            _ = CheckStatusAsync(refresh: false, announce: false);
        }

        // ── Bindable state ────────────────────────────────────────────────────────────

        private FlowToolItem? _selectedTool;
        public FlowToolItem? SelectedTool
        {
            get => _selectedTool;
            set
            {
                if (!SetProperty(ref _selectedTool, value)) return;
                if (value != null)
                {
                    var shell = CurrentShell();
                    foreach (var action in value.Actions) action.UpdateForShell(shell);
                }
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(ShellLabel));
            }
        }

        public bool HasSelection => _selectedTool != null;

        private string _searchText = "";
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (!SetProperty(ref _searchText, value ?? "")) return;
                ToolsView.Refresh();
                int count = ToolsView.Cast<object>().Count();
                SearchSummary = string.IsNullOrWhiteSpace(_searchText) ? "" : count == 1 ? "1 tool matches" : $"{count} tools match";
                LiveStatus = SearchSummary;
            }
        }

        private string _searchSummary = "";
        public string SearchSummary
        {
            get => _searchSummary;
            private set => SetProperty(ref _searchSummary, value);
        }

        /// <summary>Which shell the command previews are written for.</summary>
        public string ShellLabel
        {
            get
            {
                var shell = CurrentShell();
                return shell == ShellKind.Wsl
                    ? "Your tab runs WSL. Flows still run in the background with PowerShell or Command Prompt."
                    : $"Commands are shown for {ShellName(shell)}, the shell in your current tab.";
            }
        }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            private set
            {
                if (!SetProperty(ref _isRunning, value)) return;
                OnPropertyChanged(nameof(IsIdle));
                CommandManager.InvalidateRequerySuggested();
            }
        }
        public bool IsIdle => !_isRunning;

        private bool _isCheckingStatus;
        public bool IsCheckingStatus
        {
            get => _isCheckingStatus;
            private set
            {
                if (SetProperty(ref _isCheckingStatus, value)) CommandManager.InvalidateRequerySuggested();
            }
        }

        private string _statusSummary = "";
        public string StatusSummary
        {
            get => _statusSummary;
            private set => SetProperty(ref _statusSummary, value);
        }

        private string _stepText = "Nothing is running. Pick a tool, then run one of its actions.";
        public string StepText
        {
            get => _stepText;
            private set => SetProperty(ref _stepText, value);
        }

        private string _activityText = "";
        /// <summary>The latest download or install progress, such as "12.0 MB / 50.3 MB".</summary>
        public string ActivityText
        {
            get => _activityText;
            private set => SetProperty(ref _activityText, value);
        }

        private string _elapsedText = "";
        public string ElapsedText
        {
            get => _elapsedText;
            private set => SetProperty(ref _elapsedText, value);
        }

        private double _progressValue;
        public double ProgressValue
        {
            get => _progressValue;
            private set => SetProperty(ref _progressValue, value);
        }

        // Bound to an assertive live-region TextBlock so screen readers announce progress.
        private string _liveStatus = "";
        public string LiveStatus
        {
            get => _liveStatus;
            private set => SetProperty(ref _liveStatus, value);
        }

        // ── Tools and status ──────────────────────────────────────────────────────────

        private void BuildTools()
        {
            var previous = _selectedTool?.Name;
            Tools.Clear();

            var groups = _library.GetFlows()
                .Select((flow, index) => (flow, index))
                .GroupBy(x => (Category: string.IsNullOrWhiteSpace(x.flow.Category) ? FlowCatalog.UserCategory : x.flow.Category,
                               Tool: string.IsNullOrWhiteSpace(x.flow.Tool) ? "Other" : x.flow.Tool))
                .OrderBy(g => CategoryRank(g.Key.Category))
                .ThenBy(g => g.Min(x => x.index));

            foreach (var g in groups)
                Tools.Add(new FlowToolItem(g.Key.Tool, g.Key.Category, g.Select(x => x.flow)));

            if (previous != null)
                SelectedTool = Tools.FirstOrDefault(t => t.Name == previous) ?? SelectedTool;
        }

        private static int CategoryRank(string category)
        {
            for (int i = 0; i < FlowCatalog.CategoryOrder.Count; i++)
                if (string.Equals(FlowCatalog.CategoryOrder[i], category, StringComparison.OrdinalIgnoreCase)) return i;
            return FlowCatalog.CategoryOrder.Count - 1; // unknown categories sit just before "My flows"
        }

        private bool MatchesSearch(object item)
        {
            if (item is not FlowToolItem tool) return false;
            if (string.IsNullOrWhiteSpace(_searchText)) return true;
            return _searchText.ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .All(term => tool.SearchText.Contains(term, StringComparison.Ordinal));
        }

        /// <summary>Checks which tools are installed, several at a time. Results are cached for the
        /// session, so reopening the window is instant; <paramref name="refresh"/> checks again.</summary>
        private async Task CheckStatusAsync(bool refresh, bool announce, IEnumerable<FlowToolItem>? only = null)
        {
            if (_disposed) return;
            var targets = (only ?? Tools).Where(t => t.CanDetect).ToList();
            if (targets.Count == 0) return;

            CancellationToken ct;
            if (only == null)
            {
                _statusCts?.Cancel();
                _statusCts = new CancellationTokenSource();
                ct = _statusCts.Token;
                IsCheckingStatus = true;
                StatusSummary = "Checking which tools are installed…";
                if (announce) LiveStatus = StatusSummary;
            }
            else
            {
                ct = _statusCts?.Token ?? CancellationToken.None;
            }

            foreach (var t in targets)
                if (refresh || t.State == ToolInstallState.Unknown) t.State = ToolInstallState.Checking;

            using var gate = new SemaphoreSlim(MaxParallelChecks);
            await Task.WhenAll(targets.Select(async tool =>
            {
                try { await gate.WaitAsync(ct); }
                catch (OperationCanceledException) { return; }
                try
                {
                    var probe = await _runner.ProbeAsync(tool.DetectCommand!, useCache: !refresh, ct);
                    tool.Apply(probe);
                }
                catch (OperationCanceledException)
                {
                    // A newer check replaced this one (it sets the state) or the window closed.
                }
                catch (Exception)
                {
                    // One tool's probe failing (its process could not start, …) must not stop
                    // the other checks: show that tool's status as unknown instead.
                    tool.State = ToolInstallState.Unknown;
                }
                finally { gate.Release(); }
            }));

            if (ct.IsCancellationRequested || _disposed) return;
            if (only == null) IsCheckingStatus = false;

            var detectable = Tools.Where(t => t.CanDetect).ToList();
            int installed = detectable.Count(t => t.State == ToolInstallState.Installed);
            StatusSummary = $"{installed} of {detectable.Count} tools installed";
            if (announce) LiveStatus = $"Status updated. {StatusSummary}.";
        }

        // ── Running flows ─────────────────────────────────────────────────────────────

        private async Task RunFlowAsync(FlowActionItem? item)
        {
            if (item == null || IsRunning) return;
            var flow = item.Flow;
            if (flow.RunInTerminal)
            {
                SendToTerminal(item);
                return;
            }
            if (!Confirm(flow)) return;

            Log.Clear();
            ActivityText = "";
            ProgressValue = 0;
            StepText = $"Starting {flow.DisplayName}…";
            _topFlowName = flow.DisplayName;
            _elapsed.Restart();
            ElapsedText = "0:00";
            _elapsedTimer.Start();
            IsRunning = true;
            _runCts = new CancellationTokenSource();

            FlowResult result;
            try
            {
                var progress = new Progress<FlowProgressEvent>(OnProgress); // marshals to this (UI) thread
                result = await _runner.RunAsync(flow, CurrentShell(), progress, PromptPrerequisiteAsync, _runCts.Token);
            }
            catch (Exception ex)
            {
                result = FlowResult.Fail(ex.Message);
            }

            // Progress reports are posted to the dispatcher; let the queued ones land first.
            await Dispatcher.Yield(DispatcherPriority.Background);

            _elapsedTimer.Stop();
            _elapsed.Stop();
            ElapsedText = FormatElapsed(_elapsed.Elapsed);
            ActivityText = "";
            _runCts.Dispose();
            _runCts = null;
            IsRunning = false;

            if (result.Success)
            {
                ProgressValue = 100;
                StepText = $"{flow.DisplayName} finished in {ElapsedText}.";
                Append($"✓ {flow.DisplayName} finished.", FlowLogKind.Success);
                if (!string.IsNullOrWhiteSpace(flow.AfterRunMessage))
                    Append("→ " + flow.AfterRunMessage, FlowLogKind.Info);
                LiveStatus = $"{flow.DisplayName} finished. {flow.AfterRunMessage}".Trim();
            }
            else if (result.Cancelled)
            {
                StepText = $"{flow.DisplayName} was stopped.";
                Append("■ Stopped.", FlowLogKind.Warning);
                LiveStatus = $"{flow.DisplayName} stopped.";
            }
            else
            {
                StepText = $"{flow.DisplayName} failed.";
                Append($"✗ {result.Error}", FlowLogKind.Failure);
                LiveStatus = $"{flow.DisplayName} failed. {result.Error}";
            }

            if (flow.Kind is FlowKind.Install or FlowKind.Update or FlowKind.Uninstall)
            {
                // Installing a prerequisite (Node.js) changes another tool's status too.
                var changed = flow.Prerequisites.Count > 0
                    ? Tools.ToList()
                    : Tools.Where(t => t.Actions.Any(a => ReferenceEquals(a.Flow, flow))).ToList();
                await CheckStatusAsync(refresh: true, announce: false, only: changed);
            }
        }

        private void OnProgress(FlowProgressEvent e)
        {
            double Percent(int done) => e.StepCount > 0 ? Math.Clamp(done * 100.0 / e.StepCount, 0, 100) : 0;

            switch (e.Type)
            {
                case FlowEventType.FlowStarted:
                    if (e.FlowName != _topFlowName || Log.Count == 0)
                        Append($"▶ {e.FlowName}", FlowLogKind.Heading);
                    ProgressValue = 0;
                    StepText = $"Starting {e.FlowName}…";
                    LiveStatus = $"Starting {e.FlowName}.";
                    break;
                case FlowEventType.StepStarted:
                    Append($"• Step {e.StepNumber} of {e.StepCount}: {e.StepTitle}", FlowLogKind.Normal);
                    StepText = $"{e.FlowName}: step {e.StepNumber} of {e.StepCount}, {e.StepTitle}";
                    ProgressValue = Percent(e.StepNumber - 1);
                    ActivityText = "";
                    LiveStatus = $"Step {e.StepNumber} of {e.StepCount}: {e.StepTitle}.";
                    break;
                case FlowEventType.StepOutput:
                    Append("    " + e.Message, FlowLogKind.Output);
                    break;
                case FlowEventType.StepError:
                    Append("    " + e.Message, FlowLogKind.Failure);
                    break;
                case FlowEventType.StepWarning:
                    Append("    " + e.Message, FlowLogKind.Warning);
                    break;
                case FlowEventType.StepProgress:
                    ActivityText = e.Message ?? "";
                    break;
                case FlowEventType.StepSkipped:
                    Append($"  ⤼ {e.StepTitle}: {e.Message}", FlowLogKind.Skipped);
                    ProgressValue = Percent(e.StepNumber);
                    LiveStatus = $"{e.StepTitle}. {e.Message}";
                    break;
                case FlowEventType.StepSucceeded:
                    Append(string.IsNullOrEmpty(e.Message) ? $"  ✓ {e.StepTitle}" : $"  ✓ {e.StepTitle}: {e.Message}", FlowLogKind.Success);
                    ProgressValue = Percent(e.StepNumber);
                    ActivityText = "";
                    break;
                case FlowEventType.StepFailed:
                    Append($"  ✗ {e.StepTitle}: {e.Message}", FlowLogKind.Failure);
                    ActivityText = "";
                    LiveStatus = $"{e.StepTitle} failed. {e.Message}";
                    break;
                case FlowEventType.Warning:
                    Append("  ! " + e.Message, FlowLogKind.Warning);
                    LiveStatus = e.Message ?? "";
                    break;
                case FlowEventType.Info:
                    Append("  " + e.Message, FlowLogKind.Info);
                    LiveStatus = e.Message ?? "";
                    break;
                case FlowEventType.FlowCompleted:
                    // The top-level result is written by RunFlowAsync; this is a finished prerequisite.
                    if (e.FlowName != _topFlowName)
                        Append($"✓ {e.FlowName} finished.", FlowLogKind.Success);
                    break;
                default:
                    if (!string.IsNullOrEmpty(e.Message)) Append(e.Message, FlowLogKind.Normal);
                    break;
            }
        }

        private Task<bool> PromptPrerequisiteAsync(FlowPrerequisite pre)
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var r = MessageBox.Show(
                    $"This flow needs {pre.ToolName}, which is not installed.\n\nInstall {pre.ToolName} now, then continue?",
                    "Prerequisite required", MessageBoxButton.YesNo, MessageBoxImage.Question);
                return r == MessageBoxResult.Yes;
            }).Task;
        }

        private static bool Confirm(Flow flow)
        {
            var message = flow.ConfirmMessage
                ?? (flow.Kind == FlowKind.Uninstall ? $"This will uninstall {flow.Tool} from this computer." : null);
            if (message == null) return true;
            return MessageBox.Show($"{message}\n\nRun \"{flow.DisplayName}\" now?", "Confirm",
                       MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        /// <summary>Types the flow's commands into the active terminal tab (for sign-ins and prompts).</summary>
        private void SendToTerminal(FlowActionItem? item)
        {
            if (item == null) return;
            var flow = item.Flow;
            var shell = CurrentShell();
            var script = FlowCommands.TerminalScript(flow, shell);
            if (script == null)
            {
                MessageBox.Show(shell == ShellKind.Wsl
                        ? "Your current tab runs WSL. Switch to a PowerShell or Command Prompt tab, then try again."
                        : $"\"{flow.DisplayName}\" has no commands for {ShellName(shell)}. Switch to a PowerShell tab, then try again.",
                    "Run in terminal", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!Confirm(flow)) return;

            var tab = _mainViewModel.SelectedTab;
            if (tab == null)
            {
                MessageBox.Show("Open a terminal tab first.", "Run in terminal", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!tab.RunScript(script, flow.DisplayName))
            {
                MessageBox.Show("A command is still running in the terminal. Wait for it to finish or stop it, then try again.",
                    "Run in terminal", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Append($"↗ Sent to the terminal: {script}", FlowLogKind.Info);
            LiveStatus = $"{flow.DisplayName} is running in the terminal.";
            if (!IsRunning) CloseRequested?.Invoke();
        }

        // ── Library actions ───────────────────────────────────────────────────────────

        private void DeleteFlow(FlowActionItem? item)
        {
            if (item is not { IsUserFlow: true }) return;
            if (MessageBox.Show($"Delete your flow \"{item.Name}\"?", "Delete flow",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            _library.Save(_library.GetFlows().Where(f => !ReferenceEquals(f, item.Flow)).ToList());
            BuildTools();
            LiveStatus = $"Deleted {item.Name}.";
        }

        private void ExportFlows()
        {
            var path = _dialogService.ShowSaveFileDialog("flows.json", "JSON Files (*.json)|*.json|All files (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(_library.GetFlows().ToList(), FlowJson.Options));
                LiveStatus = $"Exported {_library.GetFlows().Count} flows.";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Export failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ImportFlows()
        {
            var path = _dialogService.ShowOpenFileDialog("JSON Files (*.json)|*.json|All files (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var imported = JsonSerializer.Deserialize<List<Flow?>>(File.ReadAllText(path), FlowJson.Options) ?? new();
                var existing = new HashSet<string>(_library.GetFlows().Select(f => f.Id), StringComparer.OrdinalIgnoreCase);
                var added = new List<Flow>();
                foreach (var f in imported)
                {
                    if (f == null || string.IsNullOrWhiteSpace(f.Id) || f.Steps.Count == 0 || !existing.Add(f.Id)) continue;
                    f.IsBuiltIn = false;
                    added.Add(f);
                }

                if (added.Count > 0)
                {
                    _library.Save(_library.GetFlows().Concat(added).ToList());
                    BuildTools();
                    _ = CheckStatusAsync(refresh: false, announce: false,
                        only: Tools.Where(t => t.Actions.Any(a => added.Contains(a.Flow))).ToList());
                }

                int skipped = imported.Count - added.Count;
                var message = $"Imported {added.Count} flow{(added.Count == 1 ? "" : "s")}." +
                              (skipped > 0 ? $" Skipped {skipped}: already present, or missing an Id or steps." : "");
                LiveStatus = message;
                MessageBox.Show(message, "Import flows", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Import failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CopyLog()
        {
            try
            {
                Clipboard.SetText(string.Join(Environment.NewLine, Log.Select(l => l.Text)));
                LiveStatus = "Log copied to the clipboard.";
            }
            catch (Exception ex)
            {
                LiveStatus = "Could not copy the log. " + ex.Message;
            }
        }

        private void OpenWebsite()
        {
            var url = SelectedTool?.Website;
            if (!FlowToolItem.IsWebLink(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not open {url}: {ex.Message}", "Website", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────────────

        private ShellKind CurrentShell()
        {
            var cmd = _mainViewModel.ActiveProfile?.Command?.ToLowerInvariant() ?? "";
            if (cmd.Contains("cmd")) return ShellKind.Cmd;
            if (cmd.Contains("wsl") || cmd.Contains("bash")) return ShellKind.Wsl;
            return ShellKind.PowerShell;
        }

        private static string ShellName(ShellKind shell) => shell switch
        {
            ShellKind.Cmd => "Command Prompt",
            ShellKind.Wsl => "WSL",
            _ => "PowerShell"
        };

        private static string FormatElapsed(TimeSpan t) =>
            t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

        private void Append(string line, FlowLogKind kind)
        {
            Log.Add(new FlowLogEntry(line, kind));
            while (Log.Count > MaxLogLines) Log.RemoveAt(0);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _statusCts?.Cancel();
            _elapsedTimer.Stop();
            GC.SuppressFinalize(this);
        }
    }
}
