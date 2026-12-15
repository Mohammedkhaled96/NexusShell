using System.Collections.Generic;

namespace NexusShell.Core
{
    /// <summary>
    /// The sent commands, oldest first, shared by every terminal tab. Each tab browses it
    /// with its own <see cref="CommandHistoryBrowser"/>.
    /// This file is compiled into both NexusShell.Core (tests) and NexusShell.App (linked).
    /// </summary>
    public sealed class CommandHistoryBuffer
    {
        private readonly List<string> _entries = new List<string>();

        /// <summary>The commands, oldest first. Only ever appended to.</summary>
        public IReadOnlyList<string> Entries => _entries;

        /// <summary>Records a sent command; blank commands and an immediate repeat are skipped.</summary>
        public void Add(string command)
        {
            if (!string.IsNullOrWhiteSpace(command) && (_entries.Count == 0 || _entries[_entries.Count - 1] != command))
            {
                _entries.Add(command);
            }
        }
    }

    /// <summary>
    /// One tab's Up / Down (and Ctrl+P / Ctrl+N) browsing of the shared history, the way
    /// PowerShell and bash do it: <see cref="Previous"/> walks back from the newest command,
    /// <see cref="Next"/> walks forward, and stepping past the newest command gives back the
    /// text that was in the box when browsing began (the unsent draft).
    /// Whatever the box holds is never lost: when it no longer shows the recalled command
    /// (the user edited or replaced it), that text becomes the new draft for Up, and Down
    /// leaves it alone.
    /// This file is compiled into both NexusShell.Core (tests) and NexusShell.App (linked).
    /// </summary>
    public sealed class CommandHistoryBrowser
    {
        private readonly IReadOnlyList<string> _entries;

        // Index of the recalled command on show; null when not browsing.
        private int? _index;

        // What the box held when browsing began.
        private string _draft = string.Empty;

        public CommandHistoryBrowser(IReadOnlyList<string> entries)
        {
            _entries = entries;
        }

        /// <summary>True while a recalled command is on show.</summary>
        public bool IsBrowsing => _index != null;

        /// <summary>Stops browsing and forgets the draft (call when a command is sent).</summary>
        public void Reset()
        {
            _index = null;
            _draft = string.Empty;
        }

        /// <summary>
        /// The command before the one on show, or null when there is none (the box keeps
        /// its text). <paramref name="currentText"/> is the box's text now.
        /// </summary>
        public string? Previous(string currentText)
        {
            if (!ShowsRecalledCommand(currentText)) Reset();

            int from = _index ?? _entries.Count;
            if (from == 0) return null;
            if (_index == null) _draft = currentText;
            _index = from - 1;
            return _entries[from - 1];
        }

        /// <summary>
        /// The command after the one on show; past the newest, the saved draft. Null (the
        /// box keeps its text) when not browsing or when the box no longer shows the
        /// recalled command. <paramref name="currentText"/> is the box's text now.
        /// </summary>
        public string? Next(string currentText)
        {
            if (!ShowsRecalledCommand(currentText))
            {
                Reset();
                return null;
            }
            if (_index is not int index) return null;

            if (index + 1 < _entries.Count)
            {
                _index = index + 1;
                return _entries[index + 1];
            }

            string draft = _draft;
            Reset();
            return draft;
        }

        // Not browsing counts as "showing": there is nothing recalled to compare with.
        private bool ShowsRecalledCommand(string currentText) =>
            _index is not int index || (index < _entries.Count && _entries[index] == currentText);
    }
}
