using System.Collections.Generic;

namespace NexusShell.App.Interfaces
{
    /// <summary>
    /// Sent commands, shared by every tab. Browsing (Up / Down) is per tab: see
    /// <c>NexusShell.Core.CommandHistoryBrowser</c>.
    /// </summary>
    public interface ICommandHistory
    {
        void Add(string command);

        /// <summary>The commands, oldest first; a live view that only grows.</summary>
        IReadOnlyList<string> GetAll();
    }
}
