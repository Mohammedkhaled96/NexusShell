using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using NexusShell.App.ViewModels;

namespace NexusShell.App.Views
{
    /// <summary>
    /// Hosts the accessible HTML output renderer (WebTerminal/terminal.html) in a
    /// WebView2. A hidden xterm.js inside the page resolves the raw ConPTY stream
    /// into clean text and renders it as accessible command-blocks — replacing the
    /// old AvalonEdit + filter pipeline. Input remains in the WPF command box.
    /// </summary>
    public partial class TerminalView : UserControl
    {
        // C# → JS (first char): 'o' output, 'c' command-start, 'e' command-end, 'x' system,
        //                       'k' clear ("kreset" when a new session replaces the old one),
        //                       's' shell, 'i' interactive prompt, 'F' open the Find bar.
        // JS → C# (first char): 'R' ready, 'r' grid size ("r<cols>x<rows>"), 'f' focus input,
        //                       'a' announce, 'd' prompt detected, 'i' prompt result.
        private TerminalTabViewModel? _vm;
        private bool _coreReady;          // CoreWebView2 created
        private bool _pageReady;          // page reported 'R'
        private readonly StringBuilder _pending = new();   // output buffered until the page is ready
        private readonly object _pendingLock = new();

        public TerminalView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            DataContextChanged += OnDataContextChanged;
            PreviewKeyDown += TerminalView_PreviewKeyDown;
        }

        private void TerminalView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F6 || e.Key == Key.Escape || (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift))
            {
                e.Handled = true;
                // WebView2 hands Escape to WPF, so the page never sees it: close the
                // Find bar from here, or it stays open after focus has left it.
                if (e.Key == Key.Escape) PostRaw("Fclose");
                var window = Window.GetWindow(this) as MainWindow ?? Application.Current.MainWindow as MainWindow;
                window?.FocusCommandInput();
            }
        }

        public void FocusTerminal()
        {
            WebTerminal.Focus();
            Keyboard.Focus(WebTerminal);
            if (_coreReady && WebTerminal.CoreWebView2 != null)
            {
                try
                {
                    WebTerminal.CoreWebView2.ExecuteScriptAsync(
                        "var block = document.querySelector('.command-block:last-child .command-output') || document.body; if (block) block.focus();");
                }
                catch { }
            }
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_coreReady) return;
            try
            {
                string userData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "NexusShell", "WebView2");
                Directory.CreateDirectory(userData);

                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                await WebTerminal.EnsureCoreWebView2Async(env);

                var core = WebTerminal.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;

                string assets = Path.Combine(AppContext.BaseDirectory, "WebTerminal");
                core.SetVirtualHostNameToFolderMapping(
                    "nexus.terminal", assets, CoreWebView2HostResourceAccessKind.Allow);

                core.WebMessageReceived += OnWebMessageReceived;

                _coreReady = true;
                WebTerminal.Source = new Uri("https://nexus.terminal/terminal.html");
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "WebView2 initialization failed in TerminalView");
                System.Diagnostics.Debug.WriteLine($"WebView2 init failed: {ex}");
            }
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is TerminalTabViewModel oldVm)
            {
                oldVm.RawOutputReceived -= OnRawOutput;
                oldVm.CommandStarted -= OnCommandStarted;
                oldVm.CommandCompleted -= OnCommandCompleted;
                oldVm.ClearScreenRequested -= OnClearScreen;
                oldVm.RendererActionRequested -= OnRendererActionRequested;
                oldVm.InteractiveScreenService.ShowPromptRequested -= OnShowPromptRequested;
            }

            if (e.NewValue is TerminalTabViewModel vm)
            {
                // WPF reuses this view when the tab is replaced (Shell menu, new tab).
                // The new session's console starts on an empty screen, so the renderer
                // must too; otherwise the old session's blocks stay on screen and its
                // hidden terminal no longer matches the new console's cursor.
                if (e.OldValue is TerminalTabViewModel && _coreReady)
                    PostRaw("kreset");

                _vm = vm;
                lock (_pendingLock) { _pending.Clear(); }

                // Snapshot scrollback BEFORE subscribing so live events arriving during
                // page load are buffered exactly once (no duplication).
                string history = vm.GetRawHistory();
                if (!string.IsNullOrEmpty(history))
                {
                    lock (_pendingLock) { _pending.Append(history); }
                }

                vm.RawOutputReceived += OnRawOutput;
                vm.CommandStarted += OnCommandStarted;
                vm.CommandCompleted += OnCommandCompleted;
                vm.ClearScreenRequested += OnClearScreen;
                vm.RendererActionRequested += OnRendererActionRequested;
                vm.InteractiveScreenService.ShowPromptRequested += OnShowPromptRequested;

                if (_coreReady && WebTerminal.CoreWebView2 != null)
                {
                    FlushPending();
                }
            }
            else
            {
                _vm = null;
            }
        }

        // Raw ConPTY output (reader thread) → buffer or forward to the renderer.
        private void OnRawOutput(string data)
        {
            if (string.IsNullOrEmpty(data)) return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnRawOutput(data)));
                return;
            }

            if (!_pageReady)
            {
                if (_coreReady && WebTerminal.CoreWebView2 != null)
                {
                    FlushPending();
                    Post('o', data);
                    return;
                }
                lock (_pendingLock) { _pending.Append(data); }
                return;
            }
            Post('o', data);
        }

        private void OnCommandStarted(string command) => Post('c', command ?? string.Empty);

        private void OnCommandCompleted() => PostRaw("e");

        private void OnClearScreen() => PostRaw("k");

        private async void OnRendererActionRequested(NexusShell.App.Models.RendererAction action)
        {
            if (!_coreReady || WebTerminal.CoreWebView2 == null) return;
            try
            {
                switch (action)
                {
                    case NexusShell.App.Models.RendererAction.Find:
                        // Keyboard focus must be inside the WebView before the page can
                        // focus its search box.
                        WebTerminal.Focus();
                        PostRaw("F");
                        break;

                    case NexusShell.App.Models.RendererAction.CloseFind:
                        PostRaw("Fclose");
                        break;

                    case NexusShell.App.Models.RendererAction.CopyLatestOutput:
                        string json = await WebTerminal.CoreWebView2.ExecuteScriptAsync(
                            "window.__nexusLatestOutput ? window.__nexusLatestOutput() : ''");
                        string text = System.Text.Json.JsonSerializer.Deserialize<string>(json) ?? string.Empty;
                        if (text.Length == 0)
                        {
                            NexusShell.App.Services.ScreenReaderAnnouncer.Speak("No output to copy.");
                            break;
                        }
                        Clipboard.SetText(text);
                        NexusShell.App.Services.ScreenReaderAnnouncer.Speak("Output copied to clipboard.");
                        break;

                    case NexusShell.App.Models.RendererAction.PreviousBlock:
                    case NexusShell.App.Models.RendererAction.NextBlock:
                        int delta = action == NexusShell.App.Models.RendererAction.PreviousBlock ? -1 : 1;
                        WebTerminal.Focus();
                        await WebTerminal.CoreWebView2.ExecuteScriptAsync(
                            "window.__nexusFocusBlock && window.__nexusFocusBlock(" + delta + ")");
                        break;
                }
            }
            catch (Exception ex)
            {
                // Clipboard locked by another program, page not ready, and the like.
                Serilog.Log.Warning(ex, "Renderer action {Action} failed", action);
            }
        }

        private void Post(char kind, string body) => PostRaw(kind + body);

        private void PostRaw(string message)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => PostRaw(message)));
                return;
            }
            if (!_coreReady || WebTerminal.CoreWebView2 == null) return;
            WebTerminal.CoreWebView2.PostWebMessageAsString(message);
        }

        private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg;
            try { msg = e.TryGetWebMessageAsString(); }
            catch { return; }
            if (string.IsNullOrEmpty(msg)) return;

            if (msg[0] == 'R')   // page ready → flush buffered output
                FlushPending();
            else if (msg[0] == 'r')   // renderer measured its grid → resize ConPTY to match
            {
                if (TryParseGrid(msg, out int cols, out int rows))
                    _vm?.Resize(cols, rows);
            }
            else if (msg[0] == 'a') // Real-time TUI item announcement
            {
                var payload = msg.Substring(1);
                if (payload.StartsWith("[chk:1]"))
                {
                    var itemName = payload.Substring(7);
                    NexusShell.App.Services.ScreenReaderAnnouncer.AnnounceCheckbox(itemName, true);
                }
                else if (payload.StartsWith("[chk:0]"))
                {
                    var itemName = payload.Substring(7);
                    NexusShell.App.Services.ScreenReaderAnnouncer.AnnounceCheckbox(itemName, false);
                }
                else if (!string.IsNullOrWhiteSpace(payload))
                {
                    NexusShell.App.Services.ScreenReaderAnnouncer.Speak(payload);
                }
            }
            else if (msg[0] == 'i')   // interactive prompt result
            {
                var resultJson = msg.Substring(1);
                _vm?.InteractiveScreenService.ResolvePrompt(resultJson);
            }
            else if (msg[0] == 'd')   // prompt detected by JS
            {
                var promptJson = msg.Substring(1);
                _vm?.HandleJsPromptDetected(promptJson);
            }
            else if (msg[0] == 'f')   // focus command input requested (F6 / Escape)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var window = Window.GetWindow(this) as MainWindow ?? Application.Current.MainWindow as MainWindow;
                    window?.FocusCommandInput();
                }));
            }
        }

        private void OnShowPromptRequested(NexusShell.App.Models.InteractiveScreenConfig config)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnShowPromptRequested(config)));
                return;
            }

            try
            {
                var dto = new
                {
                    title = config.Title,
                    description = config.Description,
                    platformName = config.PlatformName,
                    allowMultiSelect = config.AllowMultiSelect,
                    allowCancel = config.AllowCancel,
                    cancelText = config.CancelText,
                    confirmText = config.ConfirmText,
                    initialSelectedIndex = config.InitialSelectedIndex,
                    options = config.Options.Select((o, idx) => new
                    {
                        index = idx,
                        text = o.Text,
                        description = o.Description,
                        shortcutKey = o.ShortcutKey,
                        isSelected = o.IsSelected,
                        isEnabled = o.IsEnabled,
                        value = o.Tag?.ToString() ?? string.Empty
                    }).ToList()
                };

                // Check if YesNo or List or Tui selector.
                // We'll pass the type to help the JS render the correct markup
                string type = "list";
                if (config.Options.Count == 2 && 
                    (config.Options[0].Text.Equals("Yes", StringComparison.OrdinalIgnoreCase) || config.Options[0].Text.Equals("y", StringComparison.OrdinalIgnoreCase)) &&
                    (config.Options[1].Text.Equals("No", StringComparison.OrdinalIgnoreCase) || config.Options[1].Text.Equals("n", StringComparison.OrdinalIgnoreCase)))
                {
                    type = "yesno";
                }
                else if (config.KeyPressedHandler != null || config.CustomShortcuts.Count > 0)
                {
                    // If it is a TUI selection menu (like Arrow Down/Up simulation)
                    type = "tui";
                }

                var finalDto = new
                {
                    type = type,
                    title = dto.title,
                    description = dto.description,
                    platformName = dto.platformName,
                    allowMultiSelect = dto.allowMultiSelect,
                    allowCancel = dto.allowCancel,
                    cancelText = dto.cancelText,
                    confirmText = dto.confirmText,
                    currentIndex = dto.initialSelectedIndex,
                    options = dto.options
                };

                // The payload (title, options) is terminal content: never log it.
                string json = System.Text.Json.JsonSerializer.Serialize(finalDto);
                PostRaw("i" + json);

                // Focus WebView2 immediately
                WebTerminal.Focus();
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Failed to serialize prompt");
            }
        }

        private void FlushPending()
        {
            string buffered;
            lock (_pendingLock)
            {
                buffered = _pending.ToString();
                _pending.Clear();
            }
            _pageReady = true;
            if (buffered.Length > 0)
                Post('o', buffered);

            // Ask the renderer to report its grid again, so a size it measured before
            // this view model was attached is not lost.
            try
            {
                _ = WebTerminal.CoreWebView2?.ExecuteScriptAsync(
                    "window.__nexusReportGrid && window.__nexusReportGrid();");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                // The WebView is closing (or already closed): there is no grid to report.
            }
        }

        // "r<cols>x<rows>" → (cols, rows). Malformed messages are ignored.
        private static bool TryParseGrid(string msg, out int cols, out int rows)
        {
            cols = rows = 0;
            int x = msg.IndexOf('x', 1);
            return x > 1
                && int.TryParse(msg.AsSpan(1, x - 1), System.Globalization.NumberStyles.None,
                                System.Globalization.CultureInfo.InvariantCulture, out cols)
                && int.TryParse(msg.AsSpan(x + 1), System.Globalization.NumberStyles.None,
                                System.Globalization.CultureInfo.InvariantCulture, out rows);
        }
    }
}
