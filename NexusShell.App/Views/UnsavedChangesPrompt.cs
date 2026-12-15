using System.ComponentModel;
using System.Windows;
using NexusShell.App.ViewModels;

namespace NexusShell.App.Views
{
    /// <summary>
    /// Asks "Save changes?" when a manager window with unsaved edits is closed:
    /// Yes saves and closes, No closes without saving, Cancel keeps the window open.
    /// </summary>
    public static class UnsavedChangesPrompt
    {
        public static void Attach(Window window, IHasUnsavedChanges viewModel, string what)
        {
            window.Closing += (_, e) => OnClosing(window, viewModel, what, e);
        }

        private static void OnClosing(Window window, IHasUnsavedChanges viewModel, string what, CancelEventArgs e)
        {
            if (!viewModel.HasUnsavedChanges) return;

            var answer = MessageBox.Show(window,
                $"You have unsaved changes to your {what}. Save them before closing?",
                window.Title,
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question,
                MessageBoxResult.Yes);

            if (answer == MessageBoxResult.Yes)
                viewModel.SaveChanges();
            else if (answer == MessageBoxResult.Cancel)
                e.Cancel = true;
        }
    }
}
