namespace NexusShell.App.ViewModels
{
    /// <summary>
    /// A manager window's view model whose edits are kept in memory until the user
    /// saves them. The window asks before closing while <see cref="HasUnsavedChanges"/>
    /// is true (see <see cref="Views.UnsavedChangesPrompt"/>).
    /// </summary>
    public interface IHasUnsavedChanges
    {
        /// <summary>True when the list differs from what was last loaded or saved.</summary>
        bool HasUnsavedChanges { get; }

        /// <summary>Saves the list to the settings file.</summary>
        void SaveChanges();
    }
}
