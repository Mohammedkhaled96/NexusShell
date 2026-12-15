using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NexusShell.App.ViewModels;

namespace NexusShell.App.Views
{
    public partial class FlowsManagerWindow : Window
    {
        private readonly FlowsManagerViewModel _viewModel;

        public FlowsManagerWindow(FlowsManagerViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = viewModel;

            // Keep the newest log line in view.
            viewModel.Log.CollectionChanged += (_, _) =>
                Dispatcher.BeginInvoke(new Action(ScrollLogToEnd), DispatcherPriority.Background);

            // Announce status changes to screen readers (small live-region element only — freeze-safe).
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(FlowsManagerViewModel.LiveStatus))
                    AnnounceLiveStatus();
            };

            // An interactive flow was typed into the terminal: get out of the way.
            viewModel.CloseRequested += () => Dispatcher.BeginInvoke(new Action(Close));

            Loaded += (_, _) => FocusSelectedTool();
            Closing += OnClosing;
            Closed += (_, _) => viewModel.Dispose();
        }

        private void OnClosing(object? sender, CancelEventArgs e)
        {
            if (!_viewModel.IsRunning) return;
            var answer = MessageBox.Show(this, "A flow is still running. Stop it and close Flows?", "Flows",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            if (_viewModel.CancelCommand.CanExecute(null)) _viewModel.CancelCommand.Execute(null);
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var modifiers = Keyboard.Modifiers;
            if (e.Key == Key.F && modifiers == ModifierKeys.Control)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.F5 && modifiers == ModifierKeys.None)
            {
                if (_viewModel.RefreshStatusCommand.CanExecute(null)) _viewModel.RefreshStatusCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && modifiers == ModifierKeys.None)
            {
                if (SearchBox.IsKeyboardFocusWithin && SearchBox.Text.Length > 0)
                    SearchBox.Clear();
                else
                    Close();
                e.Handled = true;
            }
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Down or Key.Enter)) return;
            if (ToolsList.Items.Count == 0) return;
            if (ToolsList.SelectedItem == null || !ToolsList.Items.Contains(ToolsList.SelectedItem))
                ToolsList.SelectedIndex = 0;
            FocusSelectedTool();
            e.Handled = true;
        }

        private void ToolsList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            FocusFirstAction();
            e.Handled = true;
        }

        private void ToolsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => FocusFirstAction();

        private void FocusSelectedTool()
        {
            if (ToolsList.SelectedItem == null)
            {
                ToolsList.Focus();
                return;
            }
            ToolsList.ScrollIntoView(ToolsList.SelectedItem);
            ToolsList.UpdateLayout();
            if (ToolsList.ItemContainerGenerator.ContainerFromItem(ToolsList.SelectedItem) is ListBoxItem item)
                item.Focus();
            else
                ToolsList.Focus();
        }

        /// <summary>Moves keyboard focus to the Run button of the selected tool's first action.</summary>
        private void FocusFirstAction()
        {
            ActionsList.UpdateLayout();
            if (ActionsList.ItemContainerGenerator.ContainerFromIndex(0) is not ContentPresenter presenter) return;
            presenter.ApplyTemplate();
            if (presenter.ContentTemplate?.FindName("RunButton", presenter) is Button run)
            {
                run.BringIntoView();
                run.Focus();
            }
        }

        private void ScrollLogToEnd()
        {
            if (LogList.Items.Count > 0)
                LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
        }

        private void AnnounceLiveStatus()
        {
            try
            {
                var peer = UIElementAutomationPeer.FromElement(LiveRegion)
                           ?? UIElementAutomationPeer.CreatePeerForElement(LiveRegion);
                peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            catch
            {
                // UI Automation is non-critical.
            }
        }
    }
}
