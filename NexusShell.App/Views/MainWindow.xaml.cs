using NexusShell.App.Interfaces;
using NexusShell.App.Services;
using NexusShell.App.ViewModels;
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace NexusShell.App.Views
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly ISoundService _soundService;
        private HwndSource? _source;

        public MainWindow(MainViewModel viewModel, ISoundService soundService)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _soundService = soundService;
            DataContext = _viewModel;

            // Visual effects: fade the window in on open, and glow the command box on focus.
            VisualEffects.FadeInWindow(this);
            CommandInput.GotKeyboardFocus  += (s, e) => VisualEffects.Glow(CommandInput, true);
            CommandInput.LostKeyboardFocus += (s, e) => VisualEffects.Glow(CommandInput, false);

            // Keystroke click as the user types into the command box.
            CommandInput.PreviewTextInput += (s, e) => _soundService.Play(AppSound.KeyType);
            DataObject.AddPastingHandler(CommandInput, CommandInput_Pasting);

            // Terminal size: each tab's renderer (WebTerminal/terminal.html) measures
            // its own grid and reports it through TerminalView → TerminalTabViewModel.Resize.

            // Apply defined shortcuts
            _viewModel.ApplyShortcuts(this);
            
            CommandInput.PreviewKeyDown += CommandInput_PreviewKeyDown;
            this.PreviewKeyDown += MainWindow_PreviewKeyDown;
            
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;

            // Accessibility: speak re-read requests (Insert+B) via UI Automation.
            _viewModel.AnnounceAccessibilityRequested += OnAnnounceAccessibility;
            NexusShell.App.Services.ScreenReaderAnnouncer.AnnouncementRequested += OnAnnounceAccessibility;

            this.Loaded += MainWindow_Loaded;
            this.Closed += MainWindow_Closed;
        }

        /// <summary>
        /// Handles an accessibility announcement via UI Automation Notification event (freeze-safe, 0 blank artifacts).
        /// </summary>
        private void OnAnnounceAccessibility(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (_viewModel.IsInteractiveScreenActive) return;

                    var peer = UIElementAutomationPeer.FromElement(this) 
                               ?? UIElementAutomationPeer.CreatePeerForElement(this);
                    
                    if (peer != null)
                    {
                        peer.RaiseNotificationEvent(
                            AutomationNotificationKind.ActionCompleted,
                            AutomationNotificationProcessing.ImportantMostRecent,
                            text,
                            "Announcement"
                        );
                    }

                    ScreenReaderAnnouncer.Text = text;
                    var tbPeer = UIElementAutomationPeer.FromElement(ScreenReaderAnnouncer)
                               ?? UIElementAutomationPeer.CreatePeerForElement(ScreenReaderAnnouncer);
                    tbPeer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "ReadScreen announcement failed.");
                }
            }));
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var helper = new WindowInteropHelper(this);
            _source = HwndSource.FromHwnd(helper.Handle);
            _source.AddHook(HwndHook);

            // Register Quake Hotkey (Ctrl + `)
            NativeMethods.RegisterHotKey(helper.Handle, NativeMethods.QUAKE_HOTKEY_ID, NativeMethods.MOD_CONTROL | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_BACKTICK);
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _viewModel.AnnounceAccessibilityRequested -= OnAnnounceAccessibility;
            var helper = new WindowInteropHelper(this);
            NativeMethods.UnregisterHotKey(helper.Handle, NativeMethods.QUAKE_HOTKEY_ID);
            _source?.RemoveHook(HwndHook);
            _source = null;
        }

        private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_HOTKEY = 0x0312;
            const int WM_SYSCOMMAND = 0x0112;
            const int SC_KEYMENU = 0xF100;

            if (msg == WM_HOTKEY && wParam.ToInt32() == NativeMethods.QUAKE_HOTKEY_ID)
            {
                ToggleQuakeVisibility();
                handled = true;
            }
            else if (msg == WM_SYSCOMMAND && (wParam.ToInt32() & 0xFFF0) == SC_KEYMENU)
            {
                // When Alt key is pressed alone (lParam == 0) to invoke the menu bar,
                // activate our WPF MainMenu rather than the Win32 system window menu.
                if (lParam == IntPtr.Zero)
                {
                    handled = true;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (MainMenu.Items.Count > 0 && MainMenu.Items[0] is MenuItem firstItem)
                        {
                            firstItem.Focus();
                        }
                    }));
                }
            }
            return IntPtr.Zero;
        }

        private void ToggleQuakeVisibility()
        {
            if (this.Visibility == Visibility.Visible)
            {
                this.Hide();
            }
            else
            {
                this.Show();
                this.Activate();
                CommandInput.Focus();
            }
        }

        private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.SelectedTab))
            {
                // When tab/profile switches, auto-focus input
                // Use Dispatcher to ensure UI has updated first
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    CommandInput.Focus();
                    VisualEffects.CrossFade(TerminalHost); // gentle fade as the active terminal swaps
                }));
            }
            else if (e.PropertyName == nameof(MainViewModel.IsInteractiveScreenActive))
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_viewModel.IsInteractiveScreenActive)
                    {
                        CommandInput.IsEnabled = false;
                    }
                    else
                    {
                        CommandInput.IsEnabled = true;
                        CommandInput.Focus();
                    }
                }));
            }
        }

        private void CommandInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Tab)
            {
                e.Handled = true;
                if (_viewModel.IsSuggestionsOpen && _viewModel.Suggestions.Count > 0 && _viewModel.SelectedSuggestion != null)
                {
                    _viewModel.ApplySelectedSuggestion(_viewModel.SelectedSuggestion);
                    CommandInput.Text = _viewModel.CurrentCommand;
                    CommandInput.CaretIndex = CommandInput.Text.Length;
                }
                else
                {
                    FocusTerminalOutput();
                }
            }
            else if (CommandInput.Text.Length == 0
                     && Keyboard.Modifiers != ModifierKeys.None
                     && IsCaretKey(e.Key)
                     && _viewModel.SelectedTab?.IsCommandRunning != true)
            {
                // A window shortcut on a key the text box uses for editing (Ctrl+Left /
                // Ctrl+Right are Previous / Next Output by default) never reaches the
                // window: the box handles the key first. With nothing typed there is
                // nothing to edit, so run the shortcut instead.
                foreach (var binding in InputBindings.OfType<KeyBinding>())
                {
                    if (binding.Key == e.Key && binding.Modifiers == Keyboard.Modifiers
                        && binding.Command?.CanExecute(binding.CommandParameter) == true)
                    {
                        binding.Command.Execute(binding.CommandParameter);
                        e.Handled = true;
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Puts a line break at the caret (replacing any selection). The box doesn't accept
        /// Return itself, so plain Enter always sends; line breaks reach the shell as Enter
        /// presses (see <c>TerminalSession.WriteInput</c>), so the lines run in order.
        /// </summary>
        private void InsertLineBreak()
        {
            int start = CommandInput.SelectionStart;
            CommandInput.SelectedText = Environment.NewLine;
            CommandInput.CaretIndex = start + Environment.NewLine.Length;
            // TextChanged ran while the break was still selected, so it asked for
            // completions at the old caret (the previous line's word). Drop that request.
            _viewModel.CloseSuggestions();
        }

        /// <summary>
        /// Keys in the command box at the idle shell prompt (no command running). Sets
        /// <c>e.Handled</c> when it acts; other keys are left to the box.
        /// </summary>
        private void HandleIdlePromptKey(KeyEventArgs e)
        {
            // Shift+Enter starts a new line (a multi-line command or script), also with
            // the suggestion list open: the list closes and the word stays as typed.
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Shift)
            {
                e.Handled = true;
                InsertLineBreak();
                return;
            }

            if (_viewModel.IsSuggestionsOpen && _viewModel.Suggestions.Count > 0)
            {
                HandleSuggestionListKey(e);
                return;
            }

            bool plain = Keyboard.Modifiers == ModifierKeys.None;
            switch (e.Key)
            {
                case Key.Enter: // Key.Return is the same key
                    if (_viewModel.SendCommand.CanExecute(null))
                    {
                        e.Handled = true;
                        _viewModel.SendCommand.Execute(null);
                    }
                    break;
                case Key.Tab:
                    e.Handled = true;
                    FocusTerminalOutput();
                    break;
                // In a multi-line draft Up and Down move between its lines; they recall
                // history only from its first or last line, as PowerShell does.
                case Key.Up when plain && IsCaretOnFirstLine():
                    ShowHistoryEntry(_viewModel.PreviousCommand, e);
                    break;
                case Key.Down when plain && IsCaretOnLastLine():
                    ShowHistoryEntry(_viewModel.NextCommand, e);
                    break;
            }
        }

        private void ShowHistoryEntry(ICommand command, KeyEventArgs e)
        {
            if (!command.CanExecute(null)) return;
            e.Handled = true;
            command.Execute(null);
            CommandInput.CaretIndex = CommandInput.Text.Length;
        }

        // Logical lines (line breaks typed with Shift+Enter), not lines made by wrapping.
        private bool IsCaretOnFirstLine()
        {
            int caret = CommandInput.CaretIndex;
            return caret == 0 || CommandInput.Text.LastIndexOf('\n', caret - 1) < 0;
        }

        private bool IsCaretOnLastLine() =>
            CommandInput.Text.IndexOf('\n', CommandInput.CaretIndex) < 0;

        /// <summary>Keys while the completion list is open at the idle prompt.</summary>
        private void HandleSuggestionListKey(KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Down:
                    e.Handled = true;
                    MoveSuggestion(+1);
                    break;
                case Key.Up:
                    e.Handled = true;
                    MoveSuggestion(-1);
                    break;
                case Key.Tab:
                case Key.Enter:
                    e.Handled = true;
                    _viewModel.ApplySelectedSuggestion(_viewModel.SelectedSuggestion);
                    CommandInput.Text = _viewModel.CurrentCommand;
                    CommandInput.CaretIndex = CommandInput.Text.Length;
                    break;
                case Key.Escape:
                    e.Handled = true;
                    _viewModel.IsSuggestionsOpen = false;
                    break;
            }
        }

        private void MoveSuggestion(int step)
        {
            var suggestions = _viewModel.Suggestions;
            int idx = _viewModel.SelectedSuggestion != null
                ? suggestions.IndexOf(_viewModel.SelectedSuggestion)
                : (step > 0 ? -1 : 0);
            idx = (idx + step + suggestions.Count) % suggestions.Count;
            var item = suggestions[idx];
            _viewModel.SelectedSuggestion = item;
            _viewModel.ScreenReaderAnnouncer.Announce($"{item.ListItemText}, {idx + 1} of {suggestions.Count}");
            SuggestionList.SelectedIndex = idx;
            SuggestionList.ScrollIntoView(item);
        }

        private static bool IsCaretKey(Key key) =>
            key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown;

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // If the user is navigating the application menu bar, let WPF handle it natively (Up, Down, Left, Right, Enter, Esc).
            bool isMenuNavigating = MainMenu.IsKeyboardFocusWithin || 
                                    Keyboard.FocusedElement is MenuItem ||
                                    (e.OriginalSource is DependencyObject origDep && (origDep is MenuItem || MainMenu.IsAncestorOf(origDep))) ||
                                    (e.Source is DependencyObject srcDep && (srcDep is MenuItem || MainMenu.IsAncestorOf(srcDep)));
            if (isMenuNavigating)
            {
                return;
            }

            // ── Universal Terminal Input Streaming ───────────────────────────────
            bool isFromCommandInput = e.Source == CommandInput || 
                                      CommandInput.IsKeyboardFocusWithin || 
                                      CommandInput.IsFocused ||
                                      e.OriginalSource == CommandInput ||
                                      (e.OriginalSource is DependencyObject dep && (dep == CommandInput || CommandInput.IsAncestorOf(dep)));

            if (isFromCommandInput)
            {
                var tab = _viewModel.SelectedTab;
                if (tab != null && tab.IsCommandRunning)
                {
                    // While an interactive command / AI CLI agent is running:
                    if (e.Key == Key.Enter || e.Key == Key.Return)
                    {
                        e.Handled = true;
                        // Typed characters are streamed as they are typed and never reach
                        // the box. Text that is in it got there another way (dictation,
                        // an input method, assistive technology setting the value) and
                        // has not been sent yet: send it before the Enter, not discard it.
                        if (!string.IsNullOrEmpty(CommandInput.Text))
                            tab.SendRawString(CommandInput.Text);
                        tab.SendRawInput(new byte[] { 0x0D });
                        CommandInput.Clear();
                        return;
                    }
                    else if (e.Key == Key.Tab)
                    {
                        e.Handled = true;
                        if (_viewModel.IsSuggestionsOpen && _viewModel.Suggestions.Count > 0 && _viewModel.SelectedSuggestion != null)
                        {
                            _viewModel.ApplySelectedSuggestion(_viewModel.SelectedSuggestion);
                            CommandInput.Text = _viewModel.CurrentCommand;
                            CommandInput.CaretIndex = CommandInput.Text.Length;
                        }
                        else
                        {
                            FocusTerminalOutput();
                        }
                        return;
                    }
                    else if (e.Key == Key.Back)
                    {
                        tab.SendRawInput(new byte[] { 0x08 });
                        return;
                    }
                    else if (e.Key == Key.Space)
                    {
                        tab.SendRawInput(new byte[] { 0x20 });
                        return;
                    }
                    else if (e.Key == Key.Left)
                    {
                        tab.SendRawInput(System.Text.Encoding.ASCII.GetBytes("\x1b[D"));
                        return;
                    }
                    else if (e.Key == Key.Right)
                    {
                        tab.SendRawInput(System.Text.Encoding.ASCII.GetBytes("\x1b[C"));
                        return;
                    }
                    else if (e.Key == Key.Up)
                    {
                        e.Handled = true;
                        tab.SendRawInput(System.Text.Encoding.ASCII.GetBytes("\x1b[A"));
                        return;
                    }
                    else if (e.Key == Key.Down)
                    {
                        e.Handled = true;
                        tab.SendRawInput(System.Text.Encoding.ASCII.GetBytes("\x1b[B"));
                        return;
                    }
                    else if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        tab.SendRawInput(new byte[] { 0x1B });
                        CommandInput.Clear();
                        return;
                    }
                    else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                    {
                        e.Handled = true;
                        tab.SendRawInput(new byte[] { 0x03 });
                        CommandInput.Clear();
                        return;
                    }
                }
                else
                {
                    HandleIdlePromptKey(e);
                    if (e.Handled) return;
                }
            }

            // F6 to toggle focus between Input and Terminal (Tabs)
            if (e.Key == Key.F6)
            {
                e.Handled = true;
                if (CommandInput.IsFocused)
                {
                    FocusTerminalOutput();
                }
                else
                {
                    FocusCommandInput();
                }
            }
            // Esc to jump to Input if not already there (Global shortcut)
            else if (e.Key == Key.Escape)
            {
                if (!CommandInput.IsFocused)
                {
                    // Handled here, so the output page never sees this Escape: close
                    // its Find bar too (a no-op when the bar is not open).
                    _viewModel.SelectedTab?.RequestRendererAction(NexusShell.App.Models.RendererAction.CloseFind);
                    FocusCommandInput();
                    e.Handled = true;
                }
            }
        }

        public void FocusCommandInput()
        {
            CommandInput.Focus();
            Keyboard.Focus(CommandInput);
            CommandInput.CaretIndex = CommandInput.Text.Length;
        }

        public void FocusTerminalOutput()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var terminalView = FindVisualChild<TerminalView>(TerminalHost);
                if (terminalView != null)
                {
                    terminalView.FocusTerminal();
                }
                else
                {
                    CommandInput.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                }
            }));
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild)
                    return typedChild;
                var childOfChild = FindVisualChild<T>(child);
                if (childOfChild != null)
                    return childOfChild;
            }
            return null;
        }

        private void CommandInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_viewModel.SelectedTab?.IsCommandRunning == true)
            {
                _viewModel.IsSuggestionsOpen = false;
                return;
            }
            _viewModel.OnCommandInputChanged(CommandInput.Text, CommandInput.CaretIndex);
        }

        // Paste (Ctrl+V, Shift+Insert, context menu) while a command runs: send the text
        // to the program, as typing would, instead of leaving it in the box where Enter
        // would discard it. Line breaks become Enter presses.
        private void CommandInput_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            var tab = _viewModel.SelectedTab;
            if (tab == null || !tab.IsCommandRunning) return;

            e.CancelCommand();
            if (e.DataObject.GetData(DataFormats.UnicodeText, true) is not string text || text.Length == 0) return;
            tab.SendRawString(text.Replace("\r\n", "\r").Replace('\n', '\r'));
        }

        private void CommandInput_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // When an interactive tool / agent is running, stream characters directly to child process
            if (!string.IsNullOrEmpty(e.Text) && _viewModel.SelectedTab?.IsCommandRunning == true)
            {
                e.Handled = true;
                _viewModel.SelectedTab.SendRawString(e.Text);
            }
        }

        private void SuggestionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Announcement is handled cleanly on Up/Down navigation
        }

        private void SuggestionList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Tab)
            {
                e.Handled = true;
                if (_viewModel.SelectedSuggestion != null)
                {
                    _viewModel.ApplySelectedSuggestion(_viewModel.SelectedSuggestion);
                    CommandInput.Text = _viewModel.CurrentCommand;
                    CommandInput.Focus();
                    CommandInput.CaretIndex = CommandInput.Text.Length;
                }
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _viewModel.IsSuggestionsOpen = false;
                CommandInput.Focus();
                CommandInput.CaretIndex = CommandInput.Text.Length;
            }
            else if (e.Key == Key.Up && SuggestionList.SelectedIndex == 0)
            {
                e.Handled = true;
                CommandInput.Focus();
                CommandInput.CaretIndex = CommandInput.Text.Length;
            }
            else if (e.Key != Key.Down && e.Key != Key.Up && e.Key != Key.PageDown && e.Key != Key.PageUp && e.Key != Key.Home && e.Key != Key.End)
            {
                // If user types normal keys, return focus to CommandInput
                CommandInput.Focus();
            }
        }

        private void SuggestionList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel.SelectedSuggestion != null)
            {
                _viewModel.ApplySelectedSuggestion(_viewModel.SelectedSuggestion);
                CommandInput.Text = _viewModel.CurrentCommand;
                CommandInput.Focus();
                CommandInput.CaretIndex = CommandInput.Text.Length;
            }
        }
    }
}