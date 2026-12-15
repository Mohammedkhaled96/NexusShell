using System.Windows;
using System.Windows.Input;

namespace NexusShell.App.Views
{
    /// <summary>
    /// "Ask AI — Generate Command" input dialog: the user describes a task in plain
    /// language and the AI service turns it into a shell command.
    /// </summary>
    public partial class AICommandPromptWindow : Window
    {
        /// <summary>The text the user typed, set when they press Generate Command (or Enter).</summary>
        public string UserRequest { get; private set; } = string.Empty;

        public AICommandPromptWindow(string contextLabel)
        {
            InitializeComponent();
            ContextText.Text = contextLabel;
            Loaded += (_, _) => RequestBox.Focus();
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>
        /// Shows the dialog modally and returns the typed request, or <c>null</c> when
        /// the dialog was cancelled (Escape / close button) or the text was blank.
        /// </summary>
        public static string? Show(Window? owner, string contextLabel)
        {
            var dialog = new AICommandPromptWindow(contextLabel);
            if (owner != null && owner.IsVisible)
                dialog.Owner = owner;

            bool? result = dialog.ShowDialog();
            return result == true && !string.IsNullOrWhiteSpace(dialog.UserRequest)
                ? dialog.UserRequest
                : null;
        }

        private void GenerateButton_Click(object sender, RoutedEventArgs e)
        {
            // Nothing typed: keep the dialog open and say why, instead of closing it
            // with no request and no feedback.
            if (string.IsNullOrWhiteSpace(RequestBox.Text))
            {
                ValidationText.Visibility = Visibility.Visible;
                NexusShell.App.Services.ScreenReaderAnnouncer.Speak(
                    "Type what you want the command to do first, or press Escape to cancel.");
                RequestBox.Focus();
                return;
            }

            UserRequest = RequestBox.Text;
            DialogResult = true;   // closes the modal dialog
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Escape cancels: no request is returned and no AI call is made.
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                DialogResult = false;
            }
        }
    }
}
